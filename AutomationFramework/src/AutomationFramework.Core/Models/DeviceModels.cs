using AutomationFramework.Core.Enums;

namespace AutomationFramework.Core.Models;

/// <summary>设备描述信息</summary>
public sealed class DeviceDescriptor
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public DeviceCategory Category { get; init; } = DeviceCategory.Generic;
    public DeviceMode Mode { get; init; } = DeviceMode.Simulation;
    public DeviceState State { get; init; } = DeviceState.Unknown;
    public DeviceConnectionState ConnectionState { get; init; } = DeviceConnectionState.NotInitialized;
    public string? Description { get; init; }
    public IReadOnlyDictionary<string, string> Tags { get; init; } = new Dictionary<string, string>();
}

/// <summary>设备实时状态快照</summary>
public sealed class DeviceStatus
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public DeviceMode Mode { get; init; } = DeviceMode.Simulation;
    public DeviceState State { get; init; } = DeviceState.Unknown;
    public DeviceConnectionState ConnectionState { get; init; } = DeviceConnectionState.NotInitialized;
    public bool IsHealthy { get; init; }
    public string Message { get; init; } = string.Empty;
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.Now;
    public IReadOnlyDictionary<string, string?> Details { get; init; } = new Dictionary<string, string?>();
}

/// <summary>设备状态变化事件参数</summary>
public sealed class DeviceStatusChangedEventArgs : EventArgs
{
    public required string DeviceId { get; init; }
    public required DeviceStatus Status { get; init; }
}

/// <summary>设备模拟/真实模式变化事件参数</summary>
public sealed class DeviceModeChangedEventArgs : EventArgs
{
    public required string DeviceId { get; init; }
    public required DeviceMode Mode { get; init; }
    public string? Reason { get; init; }
}
