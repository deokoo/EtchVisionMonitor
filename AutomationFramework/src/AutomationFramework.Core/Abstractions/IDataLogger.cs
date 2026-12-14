using AutomationFramework.Core.Models;
using AutomationFramework.Core.Results;

namespace AutomationFramework.Core.Abstractions;

/// <summary>结构化数据采集与查询契约</summary>
public interface IDataLogger
{
    Task<Result> WriteAsync(DataRecord record, CancellationToken cancellationToken = default);
    Task<Result> WriteRangeAsync(IEnumerable<DataRecord> records, CancellationToken cancellationToken = default);
    Task<Result<IReadOnlyList<DataRecord>>> QueryAsync(
        string category,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken = default);
}
