namespace AutomationFramework.Core.Models;

/// <summary>工艺参数设定</summary>
public sealed class ProcessParameter
{
    public string Name { get; init; } = string.Empty;
    public double Value { get; init; }
    public double Min { get; init; }
    public double Max { get; init; }
    public string? Unit { get; init; }
}

/// <summary>工艺遥测快照</summary>
public sealed class ProcessTelemetry
{
    public string SubsystemId { get; init; } = string.Empty;
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.Now;
    public IReadOnlyDictionary<string, double> Values { get; init; } = new Dictionary<string, double>();
}

/// <summary>预防性维护任务</summary>
public sealed class PmTask
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string? DeviceId { get; init; }
    public TimeSpan Interval { get; init; } = TimeSpan.FromDays(30);
    public DateTimeOffset? LastPerformedAt { get; init; }
    public DateTimeOffset? DueAt { get; init; }
    public bool Enabled { get; init; } = true;
}

/// <summary>维护执行记录</summary>
public sealed class PmRecord
{
    public string Id { get; init; } = string.Empty;
    public string TaskId { get; init; } = string.Empty;
    public string? DeviceId { get; init; }
    public DateTimeOffset PerformedAt { get; init; } = DateTimeOffset.Now;
    public string PerformedBy { get; init; } = string.Empty;
    public bool Success { get; init; } = true;
    public string? Notes { get; init; }
}
