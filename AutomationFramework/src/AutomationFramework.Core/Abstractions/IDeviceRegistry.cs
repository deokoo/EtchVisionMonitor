using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;
using AutomationFramework.Core.Results;

namespace AutomationFramework.Core.Abstractions;

/// <summary>设备注册中心</summary>
public interface IDeviceRegistry
{
    IReadOnlyCollection<IDevice> Devices { get; }

    Task<Result> RegisterAsync(IDevice device, CancellationToken cancellationToken = default);
    Task<Result> UnregisterAsync(string deviceId, CancellationToken cancellationToken = default);
    Task<Result<IDevice>> GetAsync(string deviceId, CancellationToken cancellationToken = default);
    Task<Result<TDevice>> GetAsync<TDevice>(string deviceId, CancellationToken cancellationToken = default) where TDevice : class, IDevice;
    Task<Result<IReadOnlyCollection<IDevice>>> GetByCategoryAsync(DeviceCategory category, CancellationToken cancellationToken = default);
    Task<Result<IReadOnlyList<DeviceStatus>>> GetAllStatusAsync(CancellationToken cancellationToken = default);

    event EventHandler<DeviceStatusChangedEventArgs>? DeviceStatusChanged;
}
