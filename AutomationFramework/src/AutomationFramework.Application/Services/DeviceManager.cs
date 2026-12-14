using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;
using AutomationFramework.Core.Results;
using AutomationFramework.Core.Services;

namespace AutomationFramework.Application.Services;

/// <summary>设备模式切换完成事件参数。</summary>
public sealed class DeviceModeSwitchCompletedEventArgs : EventArgs
{
    public required bool IsGlobal { get; init; }
    public required string DeviceId { get; init; }
    public required DeviceMode Mode { get; init; }
    public required bool IsSuccess { get; init; }
    public required string Message { get; init; }
}

/// <summary>
/// 设备生命周期管理：按配置创建并注册设备；在全局或单设备模式切换时
/// 停止、注销并按新模式重新创建设备实例，实现模拟/真实的运行时热切换。
/// </summary>
public sealed class DeviceManager : IAsyncDisposable
{
    private static readonly TimeSpan OperationTimeout = TimeSpan.FromSeconds(8);

    private readonly IDeviceRegistry _registry;
    private readonly IDeviceFactory _factory;
    private readonly IDeviceModePolicy _modePolicy;
    private readonly AppConfiguration _configuration;
    private readonly IFrameworkLogger _logger;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private int _internalChange;
    private bool _disposed;

    public DeviceManager(
        IDeviceRegistry registry,
        IDeviceFactory factory,
        IDeviceModePolicy modePolicy,
        AppConfiguration configuration,
        IFrameworkLogger logger)
    {
        _registry = registry;
        _factory = factory;
        _modePolicy = modePolicy;
        _configuration = configuration;
        _logger = logger;

        _modePolicy.ModeChanged += OnModeChanged;
    }

    /// <summary>模式切换（含设备重建）完成后触发。</summary>
    public event EventHandler<DeviceModeSwitchCompletedEventArgs>? ModeSwitchCompleted;

    /// <summary>是否正在进行设备创建或重建。</summary>
    public bool IsSwitching => _gate.CurrentCount == 0;

    /// <summary>按配置创建、注册并启动全部启用的设备。</summary>
    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            foreach (var deviceConfiguration in _configuration.Devices.Where(item => item.Enabled))
            {
                IDevice? device;
                try
                {
                    var created = await _factory.CreateAsync(deviceConfiguration, cancellationToken: cancellationToken);
                    device = created.IsSuccess ? created.Value : null;
                    if (device is null)
                    {
                        _logger.Log(
                            LogLevel.Warning,
                            $"设备 {deviceConfiguration.Id} 创建失败：{created.Message}",
                            source: nameof(DeviceManager));
                        continue;
                    }
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    _logger.Log(
                        LogLevel.Warning,
                        $"设备 {deviceConfiguration.Id} 创建异常：{exception.Message}",
                        exception,
                        source: nameof(DeviceManager));
                    continue;
                }

                await RegisterAsync(device, cancellationToken);

                // 初次启动：初始化并连接；失败只记录日志，设备仍显示在列表中。
                await RunLifecycleAsync(device, cancellationToken, null);
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>切换全局模式：所有未设置单独覆盖的设备按新模式重建。</summary>
    public async Task<Result> SwitchGlobalModeAsync(
        DeviceMode mode,
        string? reason = null,
        CancellationToken cancellationToken = default)
    {
        if (_modePolicy.GlobalMode == mode)
        {
            return Result.Ok("全局模式未变化");
        }

        var previous = _modePolicy.GlobalMode;
        ApplyPolicy(() => _modePolicy.SetGlobalMode(mode, reason));
        var result = await RebuildAsync(Array.Empty<string>(), allDevices: true, isGlobal: true, cancellationToken);

        // 没有任何设备成功进入目标模式：把策略恢复为切换前的模式，避免“全局显示真实、实际全部模拟”。
        if (!result.IsSuccess && !_registry.Devices.Any(device => device.Mode == mode))
        {
            ApplyPolicy(() => _modePolicy.SetGlobalMode(previous, reason));
        }

        return result;
    }

    /// <summary>设置单设备模式覆盖并重建该设备。</summary>
    public async Task<Result> SwitchDeviceModeAsync(
        string deviceId,
        DeviceMode mode,
        string? reason = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(deviceId))
        {
            return Result.Fail("设备 Id 不能为空", "INVALID_DEVICE_ID");
        }

        if (_modePolicy.ResolveMode(deviceId) == mode && _registry.Devices.Any(item => item.Id == deviceId && item.Mode == mode))
        {
            return Result.Ok($"设备 {deviceId} 已处于 {mode} 模式");
        }

        var hadOverride = _modePolicy.Overrides.TryGetValue(deviceId, out var previousOverride);
        ApplyPolicy(() => _modePolicy.SetDeviceMode(deviceId, mode, reason));
        var result = await RebuildAsync(new[] { deviceId }, allDevices: false, isGlobal: false, cancellationToken);

        // 该设备未能进入目标模式：恢复切换前的单独设置（原先没有则继续跟随全局）。
        if (!result.IsSuccess && !_registry.Devices.Any(item => item.Id == deviceId && item.Mode == mode))
        {
            ApplyPolicy(() => _modePolicy.SetDeviceMode(deviceId, hadOverride ? previousOverride : null, reason));
        }

        return result;
    }

    /// <summary>清除单设备模式覆盖，设备跟随全局模式。</summary>
    public async Task<Result> ClearDeviceModeAsync(string deviceId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(deviceId))
        {
            return Result.Fail("设备 Id 不能为空", "INVALID_DEVICE_ID");
        }

        ApplyPolicy(() => _modePolicy.ClearDeviceMode(deviceId));
        return await RebuildAsync(new[] { deviceId }, allDevices: false, isGlobal: false, cancellationToken);
    }

    /// <inheritdoc />
    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _modePolicy.ModeChanged -= OnModeChanged;

        await _gate.WaitAsync(CancellationToken.None);
        try
        {
            foreach (var device in _registry.Devices)
            {
                try
                {
                    await device.DisposeAsync();
                }
                catch (Exception exception)
                {
                    _logger.Log(
                        LogLevel.Warning,
                        $"释放设备 {device.Id} 异常：{exception.Message}",
                        exception,
                        source: nameof(DeviceManager));
                }

                await _registry.UnregisterAsync(device.Id, CancellationToken.None);
            }
        }
        finally
        {
            _gate.Release();
        }

        _gate.Dispose();
    }

    /// <summary>在本类内部修改策略时抑制事件触发的二次重建。</summary>
    private void ApplyPolicy(Action action)
    {
        Interlocked.Increment(ref _internalChange);
        try
        {
            action();
        }
        finally
        {
            Interlocked.Decrement(ref _internalChange);
        }
    }

    private void OnModeChanged(object? sender, DeviceModeChangedEventArgs args)
    {
        if (Volatile.Read(ref _internalChange) != 0 || _disposed)
        {
            return;
        }

        var isGlobal = args.DeviceId == "*";
        var deviceId = args.DeviceId;
        _ = Task.Run(async () =>
        {
            try
            {
                await RebuildAsync(
                    isGlobal ? Array.Empty<string>() : new[] { deviceId },
                    allDevices: isGlobal,
                    isGlobal: isGlobal,
                    CancellationToken.None);
            }
            catch (Exception exception)
            {
                _logger.Log(
                    LogLevel.Error,
                    $"响应模式变化重建设备失败：{exception.Message}",
                    exception,
                    source: nameof(DeviceManager));
            }
        });
    }

    private async Task RegisterAsync(IDevice device, CancellationToken cancellationToken)
    {
        var registerResult = await _registry.RegisterAsync(device, cancellationToken);
        if (!registerResult.IsSuccess)
        {
            _logger.Log(
                LogLevel.Warning,
                $"设备 {device.Id} 注册失败：{registerResult.Message}",
                source: nameof(DeviceManager));
        }
    }

    private async Task<Result> RebuildAsync(
        string[] deviceIds,
        bool allDevices,
        bool isGlobal,
        CancellationToken cancellationToken)
    {
        var summary = new OperationSummary();
        var targetId = deviceIds.FirstOrDefault() ?? string.Empty;

        await _gate.WaitAsync(cancellationToken);
        try
        {
            var targets = _registry.Devices
                .Where(device => allDevices || deviceIds.Contains(device.Id, StringComparer.OrdinalIgnoreCase))
                .ToArray();

            // 先全部停止并断开，避免运动设备在重建过程中继续动作。
            foreach (var device in targets)
            {
                await RunSafelyAsync(device, (item, token) => item.StopAsync(token), cancellationToken, summary);
                await RunSafelyAsync(device, (item, token) => item.DisconnectAsync(token), cancellationToken, summary);
            }

            foreach (var previous in targets)
            {
                var configuration = previous.Configuration;
                var previousMode = previous.Mode;
                var targetMode = _modePolicy.ResolveMode(configuration);

                await _registry.UnregisterAsync(previous.Id, cancellationToken);
                try
                {
                    await previous.DisposeAsync();
                }
                catch (Exception exception)
                {
                    _logger.Log(
                        LogLevel.Warning,
                        $"释放旧设备 {previous.Id} 异常：{exception.Message}",
                        exception,
                        source: nameof(DeviceManager));
                }

                var created = await _factory.CreateAsync(configuration, targetMode, cancellationToken);
                var device = created.IsSuccess ? created.Value : null;
                if (device is null)
                {
                    // 目标模式不可用（缺少真实实现或厂商 SDK）时回退到切换前的模式，保证设备不丢失。
                    var fallback = await _factory.CreateAsync(configuration, previousMode, cancellationToken);
                    device = fallback.IsSuccess ? fallback.Value : null;
                    if (device is null)
                    {
                        summary.Fail($"设备 {configuration.Id} 无法以 {targetMode} 或 {previousMode} 模式创建：{created.Message}");
                        continue;
                    }

                    summary.Fail($"设备 {configuration.Id} 不支持 {targetMode} 模式（{created.Message}），已保持 {previousMode}");
                }
                else if (device.Mode != targetMode)
                {
                    summary.Warn($"{device.Id} 以 {targetMode} 模式创建，但实现为 {device.BackendDescription()}");
                }

                await RegisterAsync(device, cancellationToken);
                await RunLifecycleAsync(device, cancellationToken, summary);
            }
        }
        catch (OperationCanceledException)
        {
            return Result.Fail("模式切换已取消", "CANCELLED");
        }
        finally
        {
            _gate.Release();
        }

        var isSuccess = summary.Failures.Count == 0;
        var message = summary.Build();
        ModeSwitchCompleted?.Invoke(this, new DeviceModeSwitchCompletedEventArgs
        {
            IsGlobal = isGlobal,
            DeviceId = isGlobal ? "*" : targetId,
            Mode = isGlobal ? _modePolicy.GlobalMode : _modePolicy.ResolveMode(targetId),
            IsSuccess = isSuccess,
            Message = message
        });

        return isSuccess
            ? Result.Ok(string.IsNullOrWhiteSpace(message) ? "模式切换完成" : message)
            : Result.Fail(message, "MODE_SWITCH_PARTIAL");
    }

    private async Task RunLifecycleAsync(IDevice device, CancellationToken cancellationToken, OperationSummary? summary)
    {
        var initialize = await RunSafelyAsync(device, (item, token) => item.InitializeAsync(token), cancellationToken, summary);
        if (!initialize)
        {
            return;
        }

        var connect = await RunSafelyAsync(device, (item, token) => item.ConnectAsync(token), cancellationToken, summary);
        if (!connect)
        {
            return;
        }

        await RunSafelyAsync(device, (item, token) => item.StartAsync(token), cancellationToken, summary);
    }

    /// <summary>执行单步操作并带超时保护；连接/启动失败记为警告（实机离线属正常可恢复状态）。</summary>
    private async Task<bool> RunSafelyAsync(
        IDevice device,
        Func<IDevice, CancellationToken, Task<Result>> operation,
        CancellationToken cancellationToken,
        OperationSummary? summary)
    {
        try
        {
            var result = await operation(device, cancellationToken).WaitAsync(OperationTimeout, cancellationToken);
            if (!result.IsSuccess)
            {
                summary?.Warn($"{device.Id}：{result.Message}");
            }

            return result.IsSuccess;
        }
        catch (TimeoutException)
        {
            summary?.Warn($"{device.Id} 操作超时（{OperationTimeout.TotalSeconds:0}s）");
            return false;
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            summary?.Warn($"{device.Id} 操作被取消");
            return false;
        }
        catch (Exception exception)
        {
            summary?.Warn($"{device.Id} 操作异常：{exception.Message}");
            return false;
        }
    }

    /// <summary>汇总一次重建中的警告与失败。</summary>
    private sealed class OperationSummary
    {
        private readonly List<string> _warnings = new();
        private readonly List<string> _failures = new();

        public IReadOnlyList<string> Failures => _failures;

        public void Warn(string text)
        {
            if (!string.IsNullOrWhiteSpace(text))
            {
                _warnings.Add(text);
            }
        }

        public void Fail(string text)
        {
            if (!string.IsNullOrWhiteSpace(text))
            {
                _failures.Add(text);
            }
        }

        public string Build() => string.Join("；", _failures.Concat(_warnings));
    }
}

/// <summary>设备后端描述扩展，用于模式切换提示。</summary>
internal static class DeviceModeDescriptionExtensions
{
    public static string BackendDescription(this IDevice device) =>
        device is ICamera camera ? $"CameraBackend.{camera.Backend}"
        : device is IMotionController motion ? $"MotionControllerBackend.{motion.Backend}"
        : device.Mode.ToString();
}