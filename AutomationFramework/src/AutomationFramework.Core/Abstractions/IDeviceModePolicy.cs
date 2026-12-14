using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;

namespace AutomationFramework.Core.Abstractions;

/// <summary>全局模拟/真实模式与单设备覆盖策略</summary>
public interface IDeviceModePolicy
{
    DeviceMode GlobalMode { get; }
    IReadOnlyDictionary<string, DeviceMode> Overrides { get; }

    DeviceMode ResolveMode(string deviceId);
    DeviceMode ResolveMode(DeviceConfiguration configuration);
    void SetGlobalMode(DeviceMode mode, string? reason = null);
    void SetDeviceMode(string deviceId, DeviceMode? mode, string? reason = null);
    void ClearDeviceMode(string deviceId);

    event EventHandler<DeviceModeChangedEventArgs>? ModeChanged;
}
