using AutomationFramework.Core.Enums;

namespace AutomationFramework.Core.Models;

/// <summary>运行日志条目</summary>
public sealed class LogEntry
{
    public LogLevel Level { get; init; } = LogLevel.Information;
    public string Message { get; init; } = string.Empty;
    public string? Source { get; init; }
    public string? Exception { get; init; }
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.Now;
    public IReadOnlyDictionary<string, string?> Properties { get; init; } = new Dictionary<string, string?>();
}

/// <summary>审计日志条目</summary>
public sealed class AuditEntry
{
    public string User { get; init; } = string.Empty;
    public string Action { get; init; } = string.Empty;
    public string Target { get; init; } = string.Empty;
    public string? Details { get; init; }
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.Now;
}

/// <summary>结构化采集数据记录</summary>
public sealed class DataRecord
{
    public string Category { get; init; } = string.Empty;
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.Now;
    public IReadOnlyDictionary<string, double> Values { get; init; } = new Dictionary<string, double>();
    public IReadOnlyDictionary<string, string?> Tags { get; init; } = new Dictionary<string, string?>();
}

/// <summary>用户信息</summary>
public sealed class UserInfo
{
    public string Id { get; init; } = string.Empty;
    public string UserName { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public PermissionLevel Permission { get; init; } = PermissionLevel.Operator;
}
