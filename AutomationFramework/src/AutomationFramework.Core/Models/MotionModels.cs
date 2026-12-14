using AutomationFramework.Core.Enums;

namespace AutomationFramework.Core.Models;

/// <summary>运动轴配置</summary>
public sealed class AxisConfiguration
{
    public int Index { get; init; }
    public string Name { get; init; } = string.Empty;
    public AxisType Type { get; init; } = AxisType.Linear;
    public double SoftLimitMin { get; init; }
    public double SoftLimitMax { get; init; }
    public double MaxVelocity { get; init; } = 100;
    public double Acceleration { get; init; } = 500;
    public double Deceleration { get; init; } = 500;
    public double HomingVelocity { get; init; } = 10;
    public string Unit { get; init; } = "mm";
}

/// <summary>运动轴实时状态</summary>
public sealed class AxisStatus
{
    public int Index { get; init; }
    public string Name { get; init; } = string.Empty;
    public double Position { get; init; }
    public double Velocity { get; init; }
    public bool IsEnabled { get; init; }
    public bool IsMoving { get; init; }
    public bool IsHomed { get; init; }
    public bool IsAlarm { get; init; }
    public string ErrorCode { get; init; } = string.Empty;
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.Now;
}

/// <summary>运动曲线参数</summary>
public sealed class MotionProfile
{
    public double Velocity { get; init; } = 50;
    public double Acceleration { get; init; } = 300;
    public double Deceleration { get; init; } = 300;
}

/// <summary>轴状态变化事件参数</summary>
public sealed class AxisStatusChangedEventArgs : EventArgs
{
    public required AxisStatus Status { get; init; }
}
