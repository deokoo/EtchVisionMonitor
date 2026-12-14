using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Results;

namespace AutomationFramework.Core.Abstractions;

/// <summary>根据配置创建模拟或真实设备实例</summary>
public interface IDeviceFactory
{
    Task<Result<IDevice>> CreateAsync(
        DeviceConfiguration configuration,
        DeviceMode? modeOverride = null,
        CancellationToken cancellationToken = default);
}
