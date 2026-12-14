using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;
using AutomationFramework.Core.Results;

namespace AutomationFramework.Core.Abstractions;

/// <summary>所有设备的最小统一契约</summary>
public interface IDevice : IAsyncDisposable
{
    string Id { get; }
    string Name { get; }
    DeviceCategory Category { get; }
    DeviceMode Mode { get; }
    DeviceState State { get; }
    DeviceConnectionState ConnectionState { get; }
    bool IsHealthy { get; }
    DeviceConfiguration Configuration { get; }

    Task<Result> InitializeAsync(CancellationToken cancellationToken = default);
    Task<Result> ConnectAsync(CancellationToken cancellationToken = default);
    Task<Result> DisconnectAsync(CancellationToken cancellationToken = default);
    Task<Result> StartAsync(CancellationToken cancellationToken = default);
    Task<Result> StopAsync(CancellationToken cancellationToken = default);
    Task<Result<DeviceStatus>> GetStatusAsync(CancellationToken cancellationToken = default);

    event EventHandler<DeviceStatusChangedEventArgs>? StatusChanged;
}
