using AutomationFramework.Core.Models;
using AutomationFramework.Core.Results;

namespace AutomationFramework.Core.Abstractions;

/// <summary>报警接收与确认契约</summary>
public interface IAlarmSink
{
    Task<Result> RaiseAsync(AlarmEvent alarm, CancellationToken cancellationToken = default);
    Task<Result> AcknowledgeAsync(string alarmId, string user, CancellationToken cancellationToken = default);
    Task<Result> ClearAsync(string alarmId, string? user = null, CancellationToken cancellationToken = default);
    Task<Result<IReadOnlyList<AlarmEvent>>> GetActiveAsync(CancellationToken cancellationToken = default);
    Task<Result<IReadOnlyList<AlarmEvent>>> QueryAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken = default);

    event EventHandler<AlarmEvent>? AlarmChanged;
}
