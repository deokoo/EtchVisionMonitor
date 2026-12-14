using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Net.Sockets;
using System.Text;
using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;
using AutomationFramework.Core.Results;
using AutomationFramework.Core.Services;

namespace AutomationFramework.Infrastructure.Devices;

/// <summary>
/// 基于 TCP 的 HSMS 最小帧骨架：4 字节长度 + 10 字节 HSMS 头 + UTF-8 文本体。
/// 不实现完整 SECS 二进制编码，但连接、断开、收发与请求应答链路可用。
/// </summary>
public sealed class HsmsSecsGemHost : DeviceBase, ISecsGemHost
{
    private const int MaxFrameLength = 1024 * 1024;
    private readonly bool _useSimulationTransport;
    private readonly ushort _deviceId;
    private readonly int _sessionId;
    private readonly SemaphoreSlim _sendLock = new(1, 1);
    private readonly ConcurrentDictionary<string, TaskCompletionSource<SecsMessage>> _pendingReplies = new(StringComparer.Ordinal);
    private readonly ConcurrentDictionary<string, AlarmEvent> _alarms = new(StringComparer.OrdinalIgnoreCase);
    private TcpClient? _client;
    private NetworkStream? _stream;
    private CancellationTokenSource? _receiveCts;
    private Task? _receiveTask;
    private SecsGemState _communicationState = SecsGemState.Disabled;

    /// <summary>构造 HSMS 主机。</summary>
    public HsmsSecsGemHost(DeviceConfiguration configuration, IFrameworkLogger? logger = null)
        : base(configuration, logger)
    {
        _useSimulationTransport = configuration.Mode == DeviceMode.Simulation;
        _deviceId = checked((ushort)Math.Clamp(configuration.GetInt("DeviceId", 1), 0, ushort.MaxValue));
        _sessionId = Math.Clamp(configuration.GetInt("SessionId", 1), 0, int.MaxValue);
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
        if (_useSimulationTransport)
        {
            var simulated = await base.ConnectAsync(cancellationToken).ConfigureAwait(false);
            if (simulated.IsSuccess)
            {
                SetCommunicationState(SecsGemState.Connected);
                SetCommunicationState(SecsGemState.CommunicationEstablished);
            }
            return simulated;
        }

        var host = Configuration.Channel?.Host ?? Configuration.GetParameter("Host");
        var port = Configuration.Channel is { } channel && channel.Port != 0 ? channel.Port : Configuration.GetInt("Port");
        if (string.IsNullOrWhiteSpace(host) || port <= 0)
        {
            return Result.Fail("未配置 HSMS Host/Port，无法连接", "HOST_MISSING");
        }

        try
        {
            _client = new TcpClient();
            await _client.ConnectAsync(host, port, cancellationToken).ConfigureAwait(false);
            _stream = _client.GetStream();
            var result = await base.ConnectAsync(cancellationToken).ConfigureAwait(false);
            if (!result.IsSuccess)
            {
                CloseTransport();
                return result;
            }

            SetCommunicationState(SecsGemState.Connected);
            StartReceiveLoop();
            SetCommunicationState(SecsGemState.CommunicationEstablished);
            return Result.Ok("HSMS 连接已建立");
        }
        catch (Exception ex) when (ex is SocketException or IOException or OperationCanceledException)
        {
            CloseTransport();
            UpdateStatus(DeviceState.Error, DeviceConnectionState.Fault, false, $"HSMS 连接失败：{ex.Message}");
            return Result.Fail($"HSMS 连接失败：{ex.Message}", "CONNECT_FAILED");
        }
    }

    /// <inheritdoc />
    public override async Task<Result> DisconnectAsync(CancellationToken cancellationToken = default)
    {
        await StopReceiveLoopAsync().ConfigureAwait(false);
        CloseTransport();
        SetCommunicationState(SecsGemState.Disconnected);
        return await base.DisconnectAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public override async ValueTask DisposeAsync()
    {
        await StopReceiveLoopAsync().ConfigureAwait(false);
        CloseTransport();
        _sendLock.Dispose();
        await base.DisposeAsync().ConfigureAwait(false);
    }

    /// <inheritdoc />
    public Task<Result> SetControlStateAsync(bool online, CancellationToken cancellationToken = default)
    {
        if (!IsCommunicationReady())
        {
            return Task.FromResult(Result.Fail("HSMS 通信未建立，无法切换 CONTROL 状态", "NOT_READY"));
        }

        SetCommunicationState(online ? SecsGemState.ControlOnline : SecsGemState.ControlOffline);
        return Task.FromResult(Result.Ok(online ? "CONTROL 已上线" : "CONTROL 已离线"));
    }

    /// <inheritdoc />
    public async Task<Result> SendAsync(SecsMessage message, CancellationToken cancellationToken = default)
    {
        if (message is null)
        {
            return Result.Fail("SECS 消息不能为空", "ARGUMENT_NULL");
        }

        if (!IsCommunicationReady())
        {
            return Result.Fail("HSMS 通信未建立，无法发送消息", "NOT_READY");
        }

        MessageReceived?.Invoke(this, message);
        if (_useSimulationTransport)
        {
            if (message.ReplyExpected)
            {
                DeliverReply(CreateReply(message));
            }
            return Result.Ok($"消息 S{message.Stream}F{message.Function} 已模拟发送");
        }

        if (_stream is null)
        {
            return Result.Fail("HSMS 连接不可用", "NOT_CONNECTED");
        }

        var frame = EncodeFrame(message);
        await _sendLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await _stream.WriteAsync(frame, cancellationToken).ConfigureAwait(false);
            await _stream.FlushAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or OperationCanceledException)
        {
            UpdateStatus(DeviceState.Error, DeviceConnectionState.Fault, false, $"HSMS 发送失败：{ex.Message}");
            return Result.Fail($"HSMS 发送失败：{ex.Message}", "SEND_FAILED");
        }
        finally
        {
            _sendLock.Release();
        }

        return Result.Ok($"消息 S{message.Stream}F{message.Function} 已发送");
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

        var replyFunction = message.Function % 2 == 0
            ? (byte)Math.Min(255, message.Function + 1)
            : message.Function;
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
            return Result<SecsMessage?>.Ok(reply, "已收到 HSMS 应答");
        }
        catch (TimeoutException)
        {
            return Result<SecsMessage?>.Fail("等待 HSMS 应答超时", "TIMEOUT");
        }
        catch (OperationCanceledException)
        {
            return Result<SecsMessage?>.Fail("等待 HSMS 应答已取消", "CANCELLED");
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
        return await SendAsync(new SecsMessage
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
        }, cancellationToken).ConfigureAwait(false);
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

        AlarmReported?.Invoke(this, new AlarmEvent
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
        });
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

    /// <summary>将 HSMS 帧编码为字节数组。</summary>
    private byte[] EncodeFrame(SecsMessage message)
    {
        var text = string.Join(";", message.Body
            .OrderBy(pair => pair.Key, StringComparer.Ordinal)
            .Select(pair => $"{pair.Key}={pair.Value}"));
        var body = Encoding.UTF8.GetBytes(text);
        var frame = new byte[14 + body.Length];
        BinaryPrimitives.WriteInt32BigEndian(frame.AsSpan(0, 4), frame.Length);
        BinaryPrimitives.WriteUInt16BigEndian(frame.AsSpan(4, 2), message.DeviceId);
        frame[6] = message.Stream;
        frame[7] = message.Function;
        frame[8] = 0;
        frame[9] = 1;
        BinaryPrimitives.WriteInt32BigEndian(frame.AsSpan(10, 4), _sessionId);
        body.CopyTo(frame, 14);
        return frame;
    }

    /// <summary>将 HSMS 帧解码为通用 SECS 消息。</summary>
    private static SecsMessage DecodeFrame(byte[] frame)
    {
        var text = Encoding.UTF8.GetString(frame, 14, frame.Length - 14);
        var body = new Dictionary<string, object?>
        {
            ["Text"] = text,
            ["TID"] = BinaryPrimitives.ReadInt32BigEndian(frame.AsSpan(10, 4))
        };
        foreach (var part in text.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var separator = part.IndexOf('=');
            if (separator <= 0)
            {
                continue;
            }
            body[part[..separator]] = part[(separator + 1)..];
        }

        return new SecsMessage
        {
            DeviceId = BinaryPrimitives.ReadUInt16BigEndian(frame.AsSpan(4, 2)),
            Stream = frame[6],
            Function = frame[7],
            ReplyExpected = frame[7] % 2 == 0,
            Body = body
        };
    }

    private void StartReceiveLoop()
    {
        if (_stream is null || _receiveTask is { IsCompleted: false })
        {
            return;
        }

        _receiveCts = new CancellationTokenSource();
        var token = _receiveCts.Token;
        var stream = _stream;
        _receiveTask = Task.Run(async () =>
        {
            var lengthBuffer = new byte[4];
            try
            {
                while (!token.IsCancellationRequested)
                {
                    await stream.ReadExactlyAsync(lengthBuffer, token).ConfigureAwait(false);
                    var length = BinaryPrimitives.ReadInt32BigEndian(lengthBuffer);
                    if (length < 14 || length > MaxFrameLength)
                    {
                        Log(LogLevel.Warning, $"收到非法 HSMS 帧长度：{length}");
                        break;
                    }

                    var frame = new byte[length];
                    lengthBuffer.CopyTo(frame, 0);
                    await stream.ReadExactlyAsync(frame.AsMemory(4), token).ConfigureAwait(false);
                    var message = DecodeFrame(frame);
                    MessageReceived?.Invoke(this, message);
                    if (!message.ReplyExpected)
                    {
                        DeliverReply(message);
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // 正常停止。
            }
            catch (Exception ex)
            {
                Log(LogLevel.Error, "HSMS 接收循环异常", ex);
                UpdateStatus(DeviceState.Error, DeviceConnectionState.Fault, false, $"HSMS 接收异常：{ex.Message}");
            }
        }, token);
    }

    private async Task StopReceiveLoopAsync()
    {
        var cts = _receiveCts;
        var task = _receiveTask;
        _receiveCts = null;
        _receiveTask = null;
        if (cts is null)
        {
            return;
        }

        try
        {
            cts.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // 已释放，忽略。
        }

        if (task is not null)
        {
            try
            {
                await task.ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Log(LogLevel.Warning, $"停止 HSMS 接收循环时发生异常：{ex.Message}");
            }
        }

        cts.Dispose();
    }

    private void CloseTransport()
    {
        try
        {
            _stream?.Dispose();
            _client?.Dispose();
        }
        catch (Exception ex)
        {
            Log(LogLevel.Warning, $"关闭 HSMS 连接时发生异常：{ex.Message}");
        }
        finally
        {
            _stream = null;
            _client = null;
        }
    }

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
        UpdateStatus(message: $"HSMS 通信状态：{state}");
    }

    private static SecsMessage CreateReply(SecsMessage primary) => new()
    {
        Stream = primary.Stream,
        Function = (byte)Math.Min(255, primary.Function + 1),
        ReplyExpected = false,
        DeviceId = primary.DeviceId,
        Body = new Dictionary<string, object?> { ["ACK"] = true, ["TEXT"] = "OK" }
    };

    private static string BuildKey(ushort deviceId, byte stream, byte function) =>
        $"{deviceId}:{stream}:{function}";

    private void DeliverReply(SecsMessage message)
    {
        var key = BuildKey(message.DeviceId, message.Stream, message.Function);
        if (_pendingReplies.TryRemove(key, out var source))
        {
            source.TrySetResult(message);
        }
    }
}
