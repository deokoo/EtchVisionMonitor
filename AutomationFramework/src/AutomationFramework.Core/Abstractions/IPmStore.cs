using AutomationFramework.Core.Models;
using AutomationFramework.Core.Results;

namespace AutomationFramework.Core.Abstractions;

/// <summary>设备预防性维护存储契约</summary>
public interface IPmStore
{
    Task<Result<IReadOnlyList<PmTask>>> GetTasksAsync(CancellationToken cancellationToken = default);
    Task<Result<IReadOnlyList<PmTask>>> GetDueTasksAsync(CancellationToken cancellationToken = default);
    Task<Result> SaveTaskAsync(PmTask task, CancellationToken cancellationToken = default);
    Task<Result> RecordMaintenanceAsync(PmRecord record, CancellationToken cancellationToken = default);
    Task<Result<IReadOnlyList<PmRecord>>> GetRecordsAsync(string taskId, CancellationToken cancellationToken = default);
}
