using System.Collections.Concurrent;
using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;
using AutomationFramework.Core.Results;
using AutomationFramework.Core.Services;

namespace AutomationFramework.Infrastructure.Devices;

/// <summary>
/// 模拟 SECS/GEM 主机：支持 S1F13/F14 式请求应答、 CONTROL 在线/离线、报警上报与终端消息。
/// </summary>
public sealed class SimulatedSecsGemHost : DeviceBase, ISecsGemHost
{
    private readonly ConcurrentDictionary<string, AlarmEvent> _alarms = new(StringComparer.OrdinalIgnoreCase);
    private readonly ConcurrentDictionary<string, TaskCompletionSource<SecsMessage>> _pendingReplies = new(StringComparer.Ordinal);
    private readonly ushort _deviceId;
    private SecsGemState _communicationState = SecsGemState.Disabled;
    private long _messageCount;
    private long _heartbeat;
    private CancellationTokenSource? _heartbeatCts;
    private Task? _heartbeatTask;

    /// <inheritdoc />
    protected override IReadOnlyDictionary<string, string?> BuildStatusDetails()
    {
        var details = new Dictionary<string, string?>(base.BuildStatusDetails())
        {
            ["CommunicationState"] = _communicationState.ToString(),
            ["DeviceId"] = _deviceId.ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["Messages"] = Interlocked.Read(ref _messageCount).ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["Heartbeat"] = Interlocked.Read(ref _heartbeat).ToString(System.Globalization.CultureInfo.InvariantCulture),
            ["ActiveAlarms"] = _alarms.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)
        };
        return details;
    }

    /// <summary>通信建立后每秒递增心跳计数，便于在设备监控中观察实时数据。</summary>
    private void StartHeartbeat()
    {
        lock (_pendingReplies)
        {
            if (_heartbeatCts is not null)
            {
                return;
            }

            var source = new CancellationTokenSource();
            _heartbeatCts = source;
            _heartbeatTask = Task.Run(async () =>
            {
                using var timer = new PeriodicTimer(TimeSpan.FromSeconds(1));
                try
                {
                    while (await timer.WaitForNextTickAsync(source.Token).ConfigureAwait(false))
                    {
                        Interlocked.Increment(ref _heartbeat);
                    }
                }
                catch (OperationCanceledException)
                {
                    // 通信断开时退出心跳循环。
                }
            });
        }
    }

    private async Task StopHeartbeatAsync()
    {
        Task? task;
        CancellationTokenSource? source;
        lock (_pendingReplies)
        {
            source = _heartbeatCts;
            task = _heartbeatTask;
            _heartbeatCts = null;
            _heartbeatTask = null;
        }

        if (source is null)
        {
            return;
        }

        source.Cancel();
        try
        {
            await (task ?? Task.CompletedTask).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // 心跳循环被主动停止，属于正常结束。
        }
        finally
        {
            source.Dispose();
        }
    }

    /// <summary>构造模拟 SECS/GEM 主机。</summary>
    public SimulatedSecsGemHost(DeviceConfiguration configuration, IFrameworkLogger? logger = null)
        : base(configuration, logger)
    {
        _deviceId = checked((ushort)Math.Clamp(configuration.GetInt("DeviceId", 1), 0, ushort.MaxValue));
    }

    /// <inheritdoc />
    public SecsGemState CommunicationState => _communicationState;

    /// <inheritdoc />
    public event EventHandler<SecsMessage>? MessageReceived;

    /// <inheritdoc />
    public event EventHandler<SecsGemState>? CommunicationStateChanged;

    /// <inheritdoc />
    public event EventHandler<AlarmEvent>? AlarmReported;

    /// <inheritdoc />
    public event EventHandler<string>? TerminalMessageReceived;

    /// <inheritdoc />
    public override async Task<Result> ConnectAsync(CancellationToken cancellationToken = default)
    {
        var result = await base.ConnectAsync(cancellationToken).ConfigureAwait(false);
        if (result.IsSuccess)
        {
            SetCommunicationState(SecsGemState.Connected);
            SetCommunicationState(SecsGemState.CommunicationEstablished);
            StartHeartbeat();
        }
        return result;
    }

    /// <inheritdoc />
    public override async Task<Result> DisconnectAsync(CancellationToken cancellationToken = default)
    {
        await StopHeartbeatAsync().ConfigureAwait(false);
        SetCommunicationState(SecsGemState.Disconnected);
        return await base.DisconnectAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public override async ValueTask DisposeAsync()
    {
        await StopHeartbeatAsync().ConfigureAwait(false);
        await base.DisposeAsync().ConfigureAwait(false);
    }

    private void CountMessage() => Interlocked.Increment(ref _messageCount);

    /// <inheritdoc />
    public Task<Result> SetControlStateAsync(bool online, CancellationToken cancellationToken = default)
    {
        if (!IsCommunicationReady())
        {
            return Task.FromResult(Result.Fail("SECS/GEM 通信未建立，无法切换 CONTROL 状态", "NOT_READY"));
        }

        SetCommunicationState(online ? SecsGemState.ControlOnline : SecsGemState.ControlOffline);
        return Task.FromResult(Result.Ok(online ? "CONTROL 已上线" : "CONTROL 已离线"));
    }

    /// <inheritdoc />
    public Task<Result> SendAsync(SecsMessage message, CancellationToken cancellationToken = default)
    {
        if (message is null)
        {
            return Task.FromResult(Result.Fail("SECS 消息不能为空", "ARGUMENT_NULL"));
        }

        if (!IsCommunicationReady())
        {
            return Task.FromResult(Result.Fail("SECS/GEM 通信未建立，无法发送消息", "NOT_READY"));
        }

        MessageReceived?.Invoke(this, message);
        CountMessage();
        Log(LogLevel.Debug, $"模拟发送 SECS 消息 S{message.Stream}F{message.Function}");

        if (message.ReplyExpected)
        {
            var reply = CreateReply(message);
            DeliverReply(reply);
        }
        return Task.FromResult(Result.Ok($"消息 S{message.Stream}F{message.Function} 已发送"));
    }

    /// <inheritdoc />
    public async Task<Result<SecsMessage?>> SendAndWaitReplyAsync(
        SecsMessage message,
        TimeSpan timeout,
        CancellationToken cancellationToken = default)
    {
        if (message is null)
        {
            return Result<SecsMessage?>.Fail("SECS 消息不能为空", "ARGUMENT_NULL");
        }

        // 应答报文的函数号恒为主报文 Function + 1（S1F1 → S1F2），等待键必须按应答报文计算。
        var replyFunction = (byte)Math.Min(255, message.Function + 1);
        var key = BuildKey(message.DeviceId, message.Stream, replyFunction);
        var source = new TaskCompletionSource<SecsMessage>(TaskCreationOptions.RunContinuationsAsynchronously);
        _pendingReplies[key] = source;

        var sendResult = await SendAsync(message, cancellationToken).ConfigureAwait(false);
        if (!sendResult.IsSuccess)
        {
            _pendingReplies.TryRemove(key, out _);
            return Result<SecsMessage?>.Fail(sendResult.Message, sendResult.ErrorCode);
        }

        try
        {
            using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            timeoutCts.CancelAfter(timeout > TimeSpan.Zero ? timeout : TimeSpan.FromSeconds(3));
            var reply = await source.Task.WaitAsync(timeoutCts.Token).ConfigureAwait(false);
            return Result<SecsMessage?>.Ok(reply, "已收到模拟应答");
        }
        catch (TimeoutException)
        {
            return Result<SecsMessage?>.Fail("等待 SECS 应答超时", "TIMEOUT");
        }
        catch (OperationCanceledException)
        {
            return Result<SecsMessage?>.Fail("等待 SECS 应答已取消", "CANCELLED");
        }
        finally
        {
            _pendingReplies.TryRemove(key, out _);
        }
    }

    /// <inheritdoc />
    public Task<Result> ReplyAsync(
        SecsMessage primaryMessage,
        SecsMessage replyMessage,
        CancellationToken cancellationToken = default) =>
        SendAsync(replyMessage, cancellationToken);

    /// <inheritdoc />
    public async Task<Result> ReportAlarmAsync(AlarmEvent alarm, CancellationToken cancellationToken = default)
    {
        if (alarm is null || string.IsNullOrWhiteSpace(alarm.Id))
        {
            return Result.Fail("报警信息无效", "INVALID_ALARM");
        }

        _alarms[alarm.Id] = alarm;
        AlarmReported?.Invoke(this, alarm);
        var message = new SecsMessage
        {
            Stream = 5,
            Function = 1,
            ReplyExpected = true,
            DeviceId = _deviceId,
            Body = new Dictionary<string, object?>
            {
                ["ALID"] = alarm.Code,
                ["TEXT"] = alarm.Message,
                ["LEVEL"] = alarm.Level.ToString()
            }
        };
        var result = await SendAsync(message, cancellationToken).ConfigureAwait(false);
        return result.IsSuccess ? Result.Ok($"报警 {alarm.Id} 已上报") : result;
    }

    /// <inheritdoc />
    public Task<Result> ClearAlarmAsync(string alarmId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(alarmId))
        {
            return Task.FromResult(Result.Fail("报警编号不能为空", "INVALID_ALARM_ID"));
        }

        if (!_alarms.TryRemove(alarmId, out var alarm))
        {
            return Task.FromResult(Result.Fail($"报警 {alarmId} 不存在", "ALARM_NOT_FOUND"));
        }

        var cleared = new AlarmEvent
        {
            Id = alarm.Id,
            Code = alarm.Code,
            Message = alarm.Message,
            Level = alarm.Level,
            State = AlarmState.Cleared,
            Source = alarm.Source,
            DeviceId = alarm.DeviceId,
            RaisedAt = alarm.RaisedAt,
            ClearedAt = DateTimeOffset.Now
        };
        AlarmReported?.Invoke(this, cleared);
        return Task.FromResult(Result.Ok($"报警 {alarmId} 已清除"));
    }

    /// <inheritdoc />
    public async Task<Result> SendTerminalMessageAsync(string message, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(message))
        {
            return Result.Fail("终端消息不能为空", "INVALID_MESSAGE");
        }

        var result = await SendAsync(new SecsMessage
        {
            Stream = 10,
            Function = 1,
            ReplyExpected = false,
            DeviceId = _deviceId,
            Body = new Dictionary<string, object?> { ["TEXT"] = message }
        }, cancellationToken).ConfigureAwait(false);
        if (result.IsSuccess)
        {
            TerminalMessageReceived?.Invoke(this, message);
        }
        return result;
    }

    /// <summary>模拟远端注入消息，便于触发 MessageReceived 与自动应答等待逻辑。</summary>
    public Result InjectMessage(SecsMessage message)
    {
        if (message is null)
        {
            return Result.Fail("SECS 消息不能为空", "ARGUMENT_NULL");
        }

        MessageReceived?.Invoke(this, message);
        DeliverReply(message);
        return Result.Ok("模拟消息已注入");
    }

    /// <summary>从消息体读取文本字段。</summary>
    private static string? GetBodyText(SecsMessage message, string key) =>
        message.Body.TryGetValue(key, out var value) ? value?.ToString() : null;

    /// <summary>构造模拟应答消息。</summary>
    private static SecsMessage CreateReply(SecsMessage primary) => new()
    {
        Stream = primary.Stream,
        Function = (byte)Math.Min(255, primary.Function + 1),
        ReplyExpected = false,
        DeviceId = primary.DeviceId,
        Body = new Dictionary<string, object?> { ["ACK"] = true, ["TEXT"] = "OK" }
    };

    /// <summary>构造消息等待键。</summary>
    private static string BuildKey(ushort deviceId, byte stream, byte function) =>
        $"{deviceId}:{stream}:{function}";

    private bool IsCommunicationReady() => _communicationState is
        SecsGemState.CommunicationEstablished or SecsGemState.ControlOnline or SecsGemState.ControlOffline;

    private void SetCommunicationState(SecsGemState state)
    {
        if (_communicationState == state)
        {
            return;
        }

        _communicationState = state;
        CommunicationStateChanged?.Invoke(this, state);
        UpdateStatus(message: $"SECS/GEM 通信状态：{state}");
    }

    private void DeliverReply(SecsMessage message)
    {
        var key = BuildKey(message.DeviceId, message.Stream, message.Function);
        if (_pendingReplies.TryRemove(key, out var source))
        {
            source.TrySetResult(message);
        }
    }
}
