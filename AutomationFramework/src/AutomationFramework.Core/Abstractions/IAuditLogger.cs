using AutomationFramework.Core.Models;
using AutomationFramework.Core.Results;

namespace AutomationFramework.Core.Abstractions;

/// <summary>审计日志契约</summary>
public interface IAuditLogger
{
    Task<Result> WriteAsync(AuditEntry entry, CancellationToken cancellationToken = default);
    Task<Result<IReadOnlyList<AuditEntry>>> QueryAsync(
        DateTimeOffset from,
        DateTimeOffset to,
        string? user = null,
        CancellationToken cancellationToken = default);
}
