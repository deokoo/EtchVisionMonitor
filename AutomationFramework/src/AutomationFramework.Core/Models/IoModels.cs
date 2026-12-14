using AutomationFramework.Core.Enums;

namespace AutomationFramework.Core.Models;

/// <summary>IO 点定义</summary>
public sealed class IoPoint
{
    public string Id { get; init; } = string.Empty;
    public string? Name { get; init; }
    public string Address { get; init; } = string.Empty;
    public IoPointType Type { get; init; } = IoPointType.DigitalInput;
    public bool Invert { get; init; }
    public string? Unit { get; init; }
    public string? Description { get; init; }
}

/// <summary>IO 点实时值</summary>
public sealed class IoValue
{
    public string Id { get; init; } = string.Empty;
    public string Address { get; init; } = string.Empty;
    public IoPointType Type { get; init; } = IoPointType.DigitalInput;
    public object? Value { get; init; }
    public bool QualityGood { get; init; } = true;
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.Now;
}

/// <summary>IO 值变化事件参数</summary>
public sealed class IoChangedEventArgs : EventArgs
{
    public required IoValue Value { get; init; }
    public IoValue? PreviousValue { get; init; }
}
