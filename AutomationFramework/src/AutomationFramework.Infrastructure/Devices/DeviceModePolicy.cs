using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;
using AutomationFramework.Core.Services;

namespace AutomationFramework.Infrastructure.Devices;

/// <summary>
/// 全局模拟/真实模式策略：从 AppConfiguration.Simulation 初始化，支持运行时覆盖与变化事件。
/// </summary>
public sealed class DeviceModePolicy : IDeviceModePolicy
{
    private readonly object _sync = new();
    private readonly Dictionary<string, DeviceMode> _overrides;
    private readonly IFrameworkLogger? _logger;
    private DeviceMode _globalMode;

    /// <summary>构造模式策略。</summary>
    /// <param name="configuration">应用配置，为空时使用默认模拟模式。</param>
    /// <param name="logger">可选框架日志器。</param>
    public DeviceModePolicy(AppConfiguration? configuration = null, IFrameworkLogger? logger = null)
    {
        _logger = logger;
        var simulation = configuration?.Simulation ?? new SimulationConfiguration();
        _globalMode = simulation.DefaultMode;
        _overrides = new Dictionary<string, DeviceMode>(simulation.DeviceOverrides, StringComparer.OrdinalIgnoreCase);
    }

    /// <inheritdoc />
    public DeviceMode GlobalMode
    {
        get
        {
            lock (_sync)
            {
                return _globalMode;
            }
        }
    }

    /// <inheritdoc />
    public IReadOnlyDictionary<string, DeviceMode> Overrides
    {
        get
        {
            lock (_sync)
            {
                return new Dictionary<string, DeviceMode>(_overrides, StringComparer.OrdinalIgnoreCase);
            }
        }
    }

    /// <inheritdoc />
    public event EventHandler<DeviceModeChangedEventArgs>? ModeChanged;

    /// <inheritdoc />
    public DeviceMode ResolveMode(string deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId))
        {
            return GlobalMode;
        }

        lock (_sync)
        {
            return _overrides.TryGetValue(deviceId, out var mode) ? mode : _globalMode;
        }
    }

    /// <inheritdoc />
    public DeviceMode ResolveMode(DeviceConfiguration configuration) =>
        configuration is null ? GlobalMode : ResolveMode(configuration.Id);

    /// <inheritdoc />
    public void SetGlobalMode(DeviceMode mode, string? reason = null)
    {
        lock (_sync)
        {
            if (_globalMode == mode)
            {
                return;
            }
            _globalMode = mode;
        }

        Log($"全局模式切换为 {mode}");
        ModeChanged?.Invoke(this, new DeviceModeChangedEventArgs
        {
            DeviceId = "*",
            Mode = mode,
            Reason = reason
        });
    }

    /// <inheritdoc />
    public void SetDeviceMode(string deviceId, DeviceMode? mode, string? reason = null)
    {
        if (string.IsNullOrWhiteSpace(deviceId))
        {
            return;
        }

        if (mode is null)
        {
            ClearDeviceMode(deviceId);
            return;
        }

        lock (_sync)
        {
            _overrides[deviceId] = mode.Value;
        }

        Log($"设备 {deviceId} 模式覆盖为 {mode.Value}");
        ModeChanged?.Invoke(this, new DeviceModeChangedEventArgs
        {
            DeviceId = deviceId,
            Mode = mode.Value,
            Reason = reason
        });
    }

    /// <inheritdoc />
    public void ClearDeviceMode(string deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId))
        {
            return;
        }

        DeviceMode resolved;
        lock (_sync)
        {
            if (!_overrides.Remove(deviceId))
            {
                return;
            }
            resolved = _overrides.TryGetValue(deviceId, out var mode) ? mode : _globalMode;
        }

        Log($"设备 {deviceId} 模式覆盖已清除");
        ModeChanged?.Invoke(this, new DeviceModeChangedEventArgs
        {
            DeviceId = deviceId,
            Mode = resolved,
            Reason = "清除设备模式覆盖"
        });
    }

    private void Log(string message) =>
        _logger?.Log(LogLevel.Information, $"[DeviceModePolicy] {message}", null, null, nameof(DeviceModePolicy));
}
