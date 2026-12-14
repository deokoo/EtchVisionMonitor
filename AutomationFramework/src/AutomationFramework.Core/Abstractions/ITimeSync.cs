using AutomationFramework.Core.Results;

namespace AutomationFramework.Core.Abstractions;

/// <summary>时间同步服务契约</summary>
public interface ITimeSync
{
    DateTimeOffset Now { get; }
    DateTimeOffset? LastSyncedAt { get; }
    string? TimeSource { get; }

    Task<Result<DateTimeOffset>> SyncAsync(CancellationToken cancellationToken = default);
}
