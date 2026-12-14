using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;
using AutomationFramework.Core.Results;

namespace AutomationFramework.Plugins.Sample.Plugins;

/// <summary>示例插件提供的演示设备</summary>
public sealed class SampleDevice : IDevice
{
    public SampleDevice(DeviceConfiguration configuration, Core.Services.IFrameworkLogger? logger = null)
    {
        Configuration = configuration;
        Id = configuration.Id;
        Name = configuration.Name;
        Mode = configuration.Mode;
        Logger = logger;
    }

    private Core.Services.IFrameworkLogger? Logger { get; }

    public string Id { get; }
    public string Name { get; }
    public DeviceCategory Category => DeviceCategory.Generic;
    public DeviceMode Mode { get; private set; }
    public DeviceState State { get; private set; } = DeviceState.Unknown;
    public DeviceConnectionState ConnectionState { get; private set; } = DeviceConnectionState.NotInitialized;
    public bool IsHealthy => true;
    public DeviceConfiguration Configuration { get; }

    public event EventHandler<DeviceStatusChangedEventArgs>? StatusChanged;

    public Task<Result> InitializeAsync(CancellationToken cancellationToken = default)
    {
        State = DeviceState.Idle;
        ConnectionState = DeviceConnectionState.Disconnected;
        RaiseStatus();
        return Task.FromResult(Result.Ok("示例设备已初始化"));
    }

    public Task<Result> ConnectAsync(CancellationToken cancellationToken = default)
    {
        ConnectionState = DeviceConnectionState.Connected;
        RaiseStatus();
        Logger?.Log(LogLevel.Information, $"示例设备 {Id} 已连接", source: nameof(SampleDevice));
        return Task.FromResult(Result.Ok("示例设备已连接"));
    }

    public Task<Result> DisconnectAsync(CancellationToken cancellationToken = default)
    {
        ConnectionState = DeviceConnectionState.Disconnected;
        RaiseStatus();
        return Task.FromResult(Result.Ok("示例设备已断开"));
    }

    public Task<Result> StartAsync(CancellationToken cancellationToken = default)
    {
        State = DeviceState.Running;
        RaiseStatus();
        return Task.FromResult(Result.Ok("示例设备已启动"));
    }

    public Task<Result> StopAsync(CancellationToken cancellationToken = default)
    {
        State = DeviceState.Idle;
        RaiseStatus();
        return Task.FromResult(Result.Ok("示例设备已停止"));
    }

    public Task<Result<DeviceStatus>> GetStatusAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(Result<DeviceStatus>.Ok(new DeviceStatus
        {
            Id = Id,
            Name = Name,
            Mode = Mode,
            State = State,
            ConnectionState = ConnectionState,
            IsHealthy = IsHealthy
        }));

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private void RaiseStatus() =>
        StatusChanged?.Invoke(this, new DeviceStatusChangedEventArgs
        {
            DeviceId = Id,
            Status = new DeviceStatus
            {
                Id = Id,
                Name = Name,
                Mode = Mode,
                State = State,
                ConnectionState = ConnectionState,
                IsHealthy = IsHealthy
            }
        });
}
