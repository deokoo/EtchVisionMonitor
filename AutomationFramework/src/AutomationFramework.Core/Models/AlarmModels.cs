using AutomationFramework.Core.Enums;

namespace AutomationFramework.Core.Models;

/// <summary>报警记录</summary>
public sealed class AlarmEvent
{
    public string Id { get; init; } = string.Empty;
    public string Code { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
    public AlarmLevel Level { get; init; } = AlarmLevel.Warning;
    public AlarmState State { get; init; } = AlarmState.Active;
    public string? Source { get; init; }
    public string? DeviceId { get; init; }
    public DateTimeOffset RaisedAt { get; init; } = DateTimeOffset.Now;
    public DateTimeOffset? AcknowledgedAt { get; init; }
    public DateTimeOffset? ClearedAt { get; init; }
    public string? AcknowledgedBy { get; init; }
}

/// <summary>一般事件记录</summary>
public sealed class EventRecord
{
    public string Id { get; init; } = string.Empty;
    public string Category { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
    public LogLevel Level { get; init; } = LogLevel.Information;
    public string? Source { get; init; }
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.Now;
    public IReadOnlyDictionary<string, string?> Data { get; init; } = new Dictionary<string, string?>();
}
