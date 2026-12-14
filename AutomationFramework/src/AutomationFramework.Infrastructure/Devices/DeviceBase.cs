using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;
using AutomationFramework.Core.Results;
using AutomationFramework.Core.Services;

namespace AutomationFramework.Infrastructure.Devices;

/// <summary>
/// 所有设备实现的统一基类，负责通用属性、生命周期状态与状态变化事件。
/// </summary>
public abstract class DeviceBase : IDevice, IRuntimeModeDevice
{
    private readonly IFrameworkLogger? _logger;
    private bool _disposed;

    /// <summary>
    /// 使用设备配置构造设备基类实例。
    /// </summary>
    /// <param name="configuration">设备配置。</param>
    /// <param name="logger">可选框架日志器。</param>
    protected DeviceBase(DeviceConfiguration configuration, IFrameworkLogger? logger = null)
    {
        Configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        _logger = logger;
        Id = string.IsNullOrWhiteSpace(configuration.Id)
            ? $"{configuration.Category}-{Guid.NewGuid():N}"
            : configuration.Id;
        Name = string.IsNullOrWhiteSpace(configuration.Name) ? Id : configuration.Name;
        Category = configuration.Category;
        Mode = configuration.Mode;
        State = DeviceState.Unknown;
        ConnectionState = DeviceConnectionState.NotInitialized;
        IsHealthy = true;
    }

    /// <inheritdoc />
    public string Id { get; }

    /// <inheritdoc />
    public string Name { get; }

    /// <inheritdoc />
    public DeviceCategory Category { get; }

    /// <inheritdoc />
    public DeviceMode Mode { get; private set; }

    /// <inheritdoc />
    public DeviceState State { get; private set; }

    /// <inheritdoc />
    public DeviceConnectionState ConnectionState { get; private set; }

    /// <inheritdoc />
    public bool IsHealthy { get; private set; }

    /// <inheritdoc />
    public DeviceConfiguration Configuration { get; }

    /// <inheritdoc />
    public event EventHandler<DeviceStatusChangedEventArgs>? StatusChanged;

    /// <summary>获取日志器。</summary>
    protected IFrameworkLogger? Logger => _logger;

    /// <summary>获取设备是否已释放。</summary>
    protected bool IsDisposed => _disposed;

    /// <inheritdoc />
    public virtual Task<Result> InitializeAsync(CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromResult(Result.Fail("设备初始化已取消", "CANCELLED"));
        }

        if (_disposed)
        {
            return Task.FromResult(Result.Fail("设备已释放，无法初始化", "DISPOSED"));
        }

        if (ConnectionState != DeviceConnectionState.NotInitialized)
        {
            return Task.FromResult(Result.Ok("设备已初始化"));
        }

        UpdateStatus(DeviceState.Idle, DeviceConnectionState.Disconnected, true, "设备初始化完成");
        Log(AutomationFramework.Core.Enums.LogLevel.Information, $"设备 {Id} 初始化完成");
        return Task.FromResult(Result.Ok("设备初始化完成"));
    }

    /// <inheritdoc />
    public virtual async Task<Result> ConnectAsync(CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return Result.Fail("设备连接已取消", "CANCELLED");
        }

        if (_disposed)
        {
            return Result.Fail("设备已释放，无法连接", "DISPOSED");
        }

        if (ConnectionState == DeviceConnectionState.Connected)
        {
            return Result.Ok("设备已连接");
        }

        if (ConnectionState == DeviceConnectionState.NotInitialized)
        {
            var initResult = await InitializeAsync(cancellationToken).ConfigureAwait(false);
            if (!initResult.IsSuccess)
            {
                return initResult;
            }
        }

        UpdateStatus(connectionState: DeviceConnectionState.Connecting, message: "设备正在连接");
        UpdateStatus(DeviceState.Idle, DeviceConnectionState.Connected, true, "设备连接成功");
        Log(AutomationFramework.Core.Enums.LogLevel.Information, $"设备 {Id} 连接成功");
        return Result.Ok("设备连接成功");
    }

    /// <inheritdoc />
    public virtual Task<Result> DisconnectAsync(CancellationToken cancellationToken = default)
    {
        if (ConnectionState == DeviceConnectionState.NotInitialized || ConnectionState == DeviceConnectionState.Disconnected)
        {
            return Task.FromResult(Result.Ok("设备未连接"));
        }

        UpdateStatus(DeviceState.Idle, DeviceConnectionState.Disconnected, true, "设备已断开");
        Log(AutomationFramework.Core.Enums.LogLevel.Information, $"设备 {Id} 已断开");
        return Task.FromResult(Result.Ok("设备已断开"));
    }

    /// <inheritdoc />
    public virtual Task<Result> StartAsync(CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromResult(Result.Fail("设备启动已取消", "CANCELLED"));
        }

        if (ConnectionState != DeviceConnectionState.Connected)
        {
            return Task.FromResult(Result.Fail("设备未连接，无法启动", "NOT_CONNECTED"));
        }

        UpdateStatus(DeviceState.Running, message: "设备已启动");
        return Task.FromResult(Result.Ok("设备已启动"));
    }

    /// <inheritdoc />
    public virtual Task<Result> StopAsync(CancellationToken cancellationToken = default)
    {
        if (State == DeviceState.Idle || State == DeviceState.Unknown)
        {
            return Task.FromResult(Result.Ok("设备已停止"));
        }

        UpdateStatus(DeviceState.Idle, message: "设备已停止");
        return Task.FromResult(Result.Ok("设备已停止"));
    }

    /// <inheritdoc />
    public virtual Task<Result<DeviceStatus>> GetStatusAsync(CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromResult(Result<DeviceStatus>.Fail("获取状态已取消", "CANCELLED"));
        }

        var status = new DeviceStatus
        {
            Id = Id,
            Name = Name,
            Mode = Mode,
            State = State,
            ConnectionState = ConnectionState,
            IsHealthy = IsHealthy,
            Message = BuildStatusMessage(),
            Timestamp = DateTimeOffset.Now,
            Details = BuildStatusDetails()
        };
        return Task.FromResult(Result<DeviceStatus>.Ok(status));
    }

    /// <inheritdoc />
    public virtual async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        try
        {
            await StopAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Log(AutomationFramework.Core.Enums.LogLevel.Warning, $"设备 {Id} 停止时发生异常", ex);
        }

        try
        {
            await DisconnectAsync(CancellationToken.None).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Log(AutomationFramework.Core.Enums.LogLevel.Warning, $"设备 {Id} 断开时发生异常", ex);
        }

        Log(AutomationFramework.Core.Enums.LogLevel.Debug, $"设备 {Id} 已释放");
        GC.SuppressFinalize(this);
    }

    /// <summary>由工厂应用运行时模式覆盖。</summary>
    public void ApplyMode(DeviceMode mode)
    {
        if (Mode == mode)
        {
            return;
        }

        Mode = mode;
        RaiseStatusChanged("运行模式已更新");
    }

    /// <summary>
    /// 触发状态变化事件。派生类在内部状态改变后调用该方法通知订阅者。
    /// </summary>
    /// <param name="message">状态描述。</param>
    /// <param name="details">可选的附加状态明细。</param>
    protected void RaiseStatusChanged(
        string message = "",
        IReadOnlyDictionary<string, string?>? details = null)
    {
        var status = new DeviceStatus
        {
            Id = Id,
            Name = Name,
            Mode = Mode,
            State = State,
            ConnectionState = ConnectionState,
            IsHealthy = IsHealthy,
            Message = message,
            Timestamp = DateTimeOffset.Now,
            Details = details ?? new Dictionary<string, string?>()
        };
        StatusChanged?.Invoke(this, new DeviceStatusChangedEventArgs { DeviceId = Id, Status = status });
    }

    /// <summary>更新通用状态并触发一次状态变化事件。</summary>
    protected void UpdateStatus(
        DeviceState? state = null,
        DeviceConnectionState? connectionState = null,
        bool? isHealthy = null,
        string message = "",
        IReadOnlyDictionary<string, string?>? details = null)
    {
        if (state.HasValue)
        {
            State = state.Value;
        }

        if (connectionState.HasValue)
        {
            ConnectionState = connectionState.Value;
        }

        if (isHealthy.HasValue)
        {
            IsHealthy = isHealthy.Value;
        }

        RaiseStatusChanged(message, details);
    }

    /// <summary>写入结构化日志。</summary>
    protected void Log(
        AutomationFramework.Core.Enums.LogLevel level,
        string message,
        Exception? exception = null)
    {
        _logger?.Log(level, message, exception, null, GetType().Name);
    }

    /// <summary>构造默认状态描述，派生类可重写以补充信息。</summary>
    protected virtual string BuildStatusMessage() => $"{Name}：{State}";

    /// <summary>构造默认状态明细，派生类可重写以补充信息。</summary>
    protected virtual IReadOnlyDictionary<string, string?> BuildStatusDetails() =>
        new Dictionary<string, string?>
        {
            ["Category"] = Category.ToString(),
            ["Mode"] = Mode.ToString(),
            ["Description"] = Configuration.Description
        };
}
