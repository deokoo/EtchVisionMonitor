using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;
using AutomationFramework.Core.Results;
using AutomationFramework.Core.Services;

namespace AutomationFramework.Infrastructure.Devices;

/// <summary>
/// E84 接口公共基类，实现信号快照、事件通知、搬运状态机与协议扩展点。
/// </summary>
public abstract class E84InterfaceBase : DeviceBase, IE84Interface
{
    /// <summary>标准 E84 信号名称。</summary>
    protected static readonly string[] SignalNames =
    {
        "LoadRequest", "UnloadRequest", "Ready", "HoAvailable", "EmergencyStop",
        "TransferRequest", "Busy", "Complete", "Continue", "Valid"
    };

    private readonly object _sync = new();
    private CancellationTokenSource? _transferCts;
    private Task? _transferTask;
    private E84SignalSet _signals = new();
    private E84TransferInfo _transfer = new();

    /// <summary>构造 E84 接口基类。</summary>
    protected E84InterfaceBase(DeviceConfiguration configuration, IFrameworkLogger? logger)
        : base(configuration, logger)
    {
    }

    /// <inheritdoc />
    public E84PortState PortState { get; protected set; } = E84PortState.Unknown;

    /// <summary>获取当前搬运状态。</summary>
    public E84TransferState TransferState => _transfer.State;

    /// <inheritdoc />
    public event EventHandler<E84SignalChangedEventArgs>? SignalChanged;

    /// <inheritdoc />
    public event EventHandler<E84TransferStateChangedEventArgs>? TransferStateChanged;

    /// <inheritdoc />
    public virtual async Task<Result<E84SignalSet>> ReadSignalsAsync(CancellationToken cancellationToken = default)
    {
        var connected = await EnsureConnectedAsync(cancellationToken).ConfigureAwait(false);
        if (!connected.IsSuccess)
        {
            return Result<E84SignalSet>.Fail(connected.Message, connected.ErrorCode);
        }

        var result = await ReadSignalsCoreAsync(cancellationToken).ConfigureAwait(false);
        if (result.IsSuccess && result.Value is not null)
        {
            ApplyLocalSignals(result.Value);
        }
        return result;
    }

    /// <inheritdoc />
    public virtual async Task<Result> WriteSignalsAsync(
        E84SignalSet signals,
        CancellationToken cancellationToken = default)
    {
        if (signals is null)
        {
            return Result.Fail("信号集合不能为空", "ARGUMENT_NULL");
        }

        var connected = await EnsureConnectedAsync(cancellationToken).ConfigureAwait(false);
        if (!connected.IsSuccess)
        {
            return connected;
        }

        var result = await WriteSignalsCoreAsync(signals, cancellationToken).ConfigureAwait(false);
        if (result.IsSuccess)
        {
            ApplyLocalSignals(signals);
        }
        return result;
    }

    /// <inheritdoc />
    public virtual async Task<Result> SetSignalAsync(
        string signalName,
        bool value,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(signalName) || !SignalNames.Contains(signalName, StringComparer.OrdinalIgnoreCase))
        {
            return Result.Fail($"未知 E84 信号：{signalName}", "INVALID_SIGNAL");
        }

        var connected = await EnsureConnectedAsync(cancellationToken).ConfigureAwait(false);
        if (!connected.IsSuccess)
        {
            return connected;
        }

        var result = await SetSignalCoreAsync(signalName, value, cancellationToken).ConfigureAwait(false);
        if (result.IsSuccess)
        {
            ApplyLocalSignal(signalName, value);
        }
        return result;
    }

    /// <inheritdoc />
    public virtual async Task<Result> RequestTransferAsync(
        E84TransferInfo transfer,
        CancellationToken cancellationToken = default)
    {
        if (transfer is null || transfer.PortId <= 0)
        {
            return Result.Fail("搬运信息无效", "INVALID_TRANSFER");
        }

        var connected = await EnsureConnectedAsync(cancellationToken).ConfigureAwait(false);
        if (!connected.IsSuccess)
        {
            return connected;
        }

        lock (_sync)
        {
            if (_transfer.State is E84TransferState.Requested or E84TransferState.Preparing or E84TransferState.Transferring)
            {
                return Result.Fail("已有搬运任务正在进行", "TRANSFER_IN_PROGRESS");
            }
        }

        var result = await RequestTransferCoreAsync(transfer, cancellationToken).ConfigureAwait(false);
        if (!result.IsSuccess)
        {
            return result;
        }

        var current = CreateTransfer(transfer, E84TransferState.Requested);
        SetTransferState(current);
        _transferCts = new CancellationTokenSource();
        var token = _transferCts.Token;
        _transferTask = Task.Run(async () =>
        {
            try
            {
                await RunTransferAsync(current, token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                SetTransferState(CreateTransfer(current, E84TransferState.Aborted));
            }
            catch (Exception ex)
            {
                Log(LogLevel.Error, $"E84 搬运 {transfer.CarrierId} 异常", ex);
                SetTransferState(CreateTransfer(current, E84TransferState.Failed, "TRANSFER_ERROR"));
            }
        }, token);
        return Result.Ok($"端口 {transfer.PortId} 搬运请求已接收");
    }

    /// <inheritdoc />
    public virtual async Task<Result> AbortTransferAsync(int portId, CancellationToken cancellationToken = default)
    {
        var connected = await EnsureConnectedAsync(cancellationToken).ConfigureAwait(false);
        if (!connected.IsSuccess)
        {
            return connected;
        }

        CancelTransfer();
        var result = await AbortTransferCoreAsync(portId, cancellationToken).ConfigureAwait(false);
        ApplyLocalSignal("Busy", false);
        ApplyLocalSignal("Complete", false);
        SetTransferState(CreateTransfer(_transfer, E84TransferState.Aborted, "ABORTED"));
        return result.IsSuccess ? Result.Ok($"端口 {portId} 搬运已中止") : result;
    }

    /// <inheritdoc />
    public override async Task<Result> DisconnectAsync(CancellationToken cancellationToken = default)
    {
        CancelTransfer();
        return await base.DisconnectAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public override async ValueTask DisposeAsync()
    {
        CancelTransfer();
        await base.DisposeAsync().ConfigureAwait(false);
    }

    /// <inheritdoc />
    protected override IReadOnlyDictionary<string, string?> BuildStatusDetails()
    {
        var details = new Dictionary<string, string?>(base.BuildStatusDetails());
        lock (_sync)
        {
            details["PortState"] = PortState.ToString();
            details["TransferState"] = _transfer.State.ToString();
            details["CarrierId"] = _transfer.CarrierId;
            foreach (var name in SignalNames)
            {
                details[name] = GetSignal(_signals, name).ToString();
            }
        }
        return details;
    }

    /// <summary>读取信号的协议扩展点。</summary>
    protected virtual Task<Result<E84SignalSet>> ReadSignalsCoreAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Result<E84SignalSet>.Ok(SnapshotSignals()));

    /// <summary>写入信号的协议扩展点。</summary>
    protected virtual Task<Result> WriteSignalsCoreAsync(E84SignalSet signals, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok("信号已写入"));

    /// <summary>写单个信号的协议扩展点。</summary>
    protected virtual Task<Result> SetSignalCoreAsync(
        string signalName,
        bool value,
        CancellationToken cancellationToken) => Task.FromResult(Result.Ok("信号已写入"));

    /// <summary>发起搬运的协议扩展点。</summary>
    protected virtual Task<Result> RequestTransferCoreAsync(
        E84TransferInfo transfer,
        CancellationToken cancellationToken) => Task.FromResult(Result.Ok("搬运请求已发送"));

    /// <summary>中止搬运的协议扩展点。</summary>
    protected virtual Task<Result> AbortTransferCoreAsync(int portId, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok("中止命令已发送"));

    /// <summary>搬运状态推进逻辑，派生类可重写以适配真实设备流程。</summary>
    protected virtual async Task RunTransferAsync(E84TransferInfo transfer, CancellationToken cancellationToken)
    {
        await Task.Delay(80, cancellationToken).ConfigureAwait(false);
        SetTransferState(CreateTransfer(transfer, E84TransferState.Preparing));
        await Task.Delay(120, cancellationToken).ConfigureAwait(false);
        ApplyLocalSignal("Busy", true);
        ApplyLocalSignal("Complete", false);
        SetTransferState(CreateTransfer(transfer, E84TransferState.Transferring));
        await Task.Delay(200, cancellationToken).ConfigureAwait(false);
        ApplyLocalSignal("Busy", false);
        ApplyLocalSignal("Complete", true);
        SetTransferState(CreateTransfer(transfer, E84TransferState.Completed));
        UpdateStatus(DeviceState.Idle, message: $"搬运 {transfer.CarrierId} 已完成");
    }

    /// <summary>将信号快照应用到本地状态并触发变化事件。</summary>
    protected void ApplyLocalSignals(E84SignalSet signals)
    {
        foreach (var name in SignalNames)
        {
            ApplyLocalSignal(name, GetSignal(signals, name), raiseEvent: false);
        }
        lock (_sync)
        {
            _signals = signals;
            PortState = ResolvePortState(signals);
        }
    }

    /// <summary>更新单个本地信号，可选是否触发事件。</summary>
    protected void ApplyLocalSignal(string signalName, bool value, bool raiseEvent = true)
    {
        var changed = false;
        lock (_sync)
        {
            if (GetSignal(_signals, signalName) != value)
            {
                _signals = WithSignal(_signals, signalName, value);
                PortState = ResolvePortState(_signals);
                changed = true;
            }
        }

        if (changed && raiseEvent)
        {
            SignalChanged?.Invoke(this, new E84SignalChangedEventArgs
            {
                SignalName = signalName,
                Value = value,
                Timestamp = DateTimeOffset.Now
            });
        }
    }

    /// <summary>更新搬运状态并触发状态变化事件。</summary>
    protected void SetTransferState(E84TransferInfo transfer)
    {
        E84TransferState? previous;
        lock (_sync)
        {
            previous = _transfer.State;
            _transfer = transfer;
        }
        TransferStateChanged?.Invoke(this, new E84TransferStateChangedEventArgs
        {
            Transfer = transfer,
            PreviousState = previous
        });
    }

    /// <summary>基于信号集合构造当前端口状态。</summary>
    protected static E84PortState ResolvePortState(E84SignalSet signals)
    {
        if (signals.EmergencyStop)
        {
            return E84PortState.EmergencyStop;
        }
        if (signals.Busy || signals.TransferRequest)
        {
            return E84PortState.Transferring;
        }
        if (signals.LoadRequest)
        {
            return E84PortState.LoadRequire;
        }
        if (signals.UnloadRequest)
        {
            return E84PortState.UnloadRequire;
        }
        if (signals.Ready)
        {
            return E84PortState.Ready;
        }
        return signals.HoAvailable ? E84PortState.HoAvailable : E84PortState.Idle;
    }

    /// <summary>按信号名称读取布尔值。</summary>
    protected static bool GetSignal(E84SignalSet signals, string name) =>
        name.ToLowerInvariant() switch
        {
            "loadrequest" => signals.LoadRequest,
            "unloadrequest" => signals.UnloadRequest,
            "ready" => signals.Ready,
            "hoavailable" => signals.HoAvailable,
            "emergencystop" => signals.EmergencyStop,
            "transferrequest" => signals.TransferRequest,
            "busy" => signals.Busy,
            "complete" => signals.Complete,
            "continue" => signals.Continue,
            "valid" => signals.Valid,
            _ => false
        };

    /// <summary>复制信号集合并修改其中一个信号。</summary>
    protected static E84SignalSet WithSignal(E84SignalSet source, string name, bool value) => new()
    {
        LoadRequest = name.Equals(nameof(E84SignalSet.LoadRequest), StringComparison.OrdinalIgnoreCase) ? value : source.LoadRequest,
        UnloadRequest = name.Equals(nameof(E84SignalSet.UnloadRequest), StringComparison.OrdinalIgnoreCase) ? value : source.UnloadRequest,
        Ready = name.Equals(nameof(E84SignalSet.Ready), StringComparison.OrdinalIgnoreCase) ? value : source.Ready,
        HoAvailable = name.Equals(nameof(E84SignalSet.HoAvailable), StringComparison.OrdinalIgnoreCase) ? value : source.HoAvailable,
        EmergencyStop = name.Equals(nameof(E84SignalSet.EmergencyStop), StringComparison.OrdinalIgnoreCase) ? value : source.EmergencyStop,
        TransferRequest = name.Equals(nameof(E84SignalSet.TransferRequest), StringComparison.OrdinalIgnoreCase) ? value : source.TransferRequest,
        Busy = name.Equals(nameof(E84SignalSet.Busy), StringComparison.OrdinalIgnoreCase) ? value : source.Busy,
        Complete = name.Equals(nameof(E84SignalSet.Complete), StringComparison.OrdinalIgnoreCase) ? value : source.Complete,
        Continue = name.Equals(nameof(E84SignalSet.Continue), StringComparison.OrdinalIgnoreCase) ? value : source.Continue,
        Valid = name.Equals(nameof(E84SignalSet.Valid), StringComparison.OrdinalIgnoreCase) ? value : source.Valid,
        Timestamp = DateTimeOffset.Now
    };

    /// <summary>获取当前信号集合快照。</summary>
    protected E84SignalSet SnapshotSignals()
    {
        lock (_sync)
        {
            return _signals;
        }
    }

    /// <summary>确保接口已连接；模拟模式可自动连接。</summary>
    protected async Task<Result> EnsureConnectedAsync(CancellationToken cancellationToken)
    {
        if (ConnectionState == DeviceConnectionState.Connected)
        {
            return Result.Ok();
        }

        if (Mode != DeviceMode.Simulation || ConnectionState == DeviceConnectionState.Fault)
        {
            return Result.Fail("E84 接口未连接", "NOT_CONNECTED");
        }

        return await ConnectAsync(cancellationToken).ConfigureAwait(false);
    }

    private static E84TransferInfo CreateTransfer(
        E84TransferInfo source,
        E84TransferState state,
        string? errorCode = null) => new()
    {
        PortId = source.PortId,
        CarrierId = source.CarrierId,
        State = state,
        ErrorCode = errorCode,
        Timestamp = DateTimeOffset.Now
    };

    private void CancelTransfer()
    {
        var cts = _transferCts;
        var task = _transferTask;
        _transferCts = null;
        _transferTask = null;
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
                task.GetAwaiter().GetResult();
            }
            catch (Exception ex)
            {
                Log(LogLevel.Debug, $"等待搬运任务结束时发生异常：{ex.Message}");
            }
        }

        cts.Dispose();
    }
}
