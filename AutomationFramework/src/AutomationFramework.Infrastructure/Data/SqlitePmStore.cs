using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;
using AutomationFramework.Core.Results;
using AutomationFramework.Core.Services;
using Dapper;

namespace AutomationFramework.Infrastructure.Data;

/// <summary>基于 SQLite 的预防性维护任务与执行记录存储。</summary>
public sealed class SqlitePmStore : IPmStore
{
    private const string TaskColumns = "Id, Name, DeviceId, IntervalTicks, LastPerformedAt, DueAt, Enabled";
    private const string RecordColumns = "Id, TaskId, DeviceId, PerformedAt, PerformedBy, Success, Notes";

    private readonly DatabaseConfiguration _configuration;
    private readonly IFrameworkLogger? _logger;

    /// <summary>初始化维护存储。</summary>
    /// <param name="configuration">数据库连接配置。</param>
    /// <param name="logger">可选框架日志。</param>
    public SqlitePmStore(DatabaseConfiguration configuration, IFrameworkLogger? logger = null)
    {
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        _logger = logger;
    }

    /// <summary>获取全部维护任务。</summary>
    public async Task<Result<IReadOnlyList<PmTask>>> GetTasksAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await EnsureSchemaAsync(cancellationToken).ConfigureAwait(false);
            await using var connection = SqliteStoreHelper.CreateConnection(_configuration);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            var rows = await connection.QueryAsync<PmTaskRow>(new CommandDefinition(
                $"SELECT {TaskColumns} FROM PmTasks ORDER BY Id;",
                cancellationToken: cancellationToken)).ConfigureAwait(false);
            return Result<IReadOnlyList<PmTask>>.Ok(rows.Select(ToTask).ToList());
        }
        catch (Exception exception)
        {
            return LogAndFail<IReadOnlyList<PmTask>>("查询维护任务失败", exception);
        }
    }

    /// <summary>获取已到期或从未执行的启用维护任务。</summary>
    public async Task<Result<IReadOnlyList<PmTask>>> GetDueTasksAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var tasksResult = await GetTasksAsync(cancellationToken).ConfigureAwait(false);
            if (!tasksResult.IsSuccess)
            {
                return Result<IReadOnlyList<PmTask>>.Fail(tasksResult.Message, tasksResult.ErrorCode);
            }

            var now = DateTimeOffset.UtcNow;
            var due = tasksResult.Value!
                .Where(task => task.Enabled)
                .Where(task =>
                {
                    if (task.DueAt.HasValue)
                    {
                        return task.DueAt.Value <= now;
                    }

                    if (!task.LastPerformedAt.HasValue)
                    {
                        return true;
                    }

                    return task.LastPerformedAt.Value + task.Interval <= now;
                })
                .ToList();

            return Result<IReadOnlyList<PmTask>>.Ok(due);
        }
        catch (Exception exception)
        {
            return LogAndFail<IReadOnlyList<PmTask>>("查询到期维护任务失败", exception);
        }
    }

    /// <summary>新增或更新维护任务。</summary>
    public async Task<Result> SaveTaskAsync(PmTask task, CancellationToken cancellationToken = default)
    {
        if (task is null || string.IsNullOrWhiteSpace(task.Id))
        {
            return Result.Fail("维护任务及编号不能为空。", "PM_TASK_ID_EMPTY");
        }

        try
        {
            await EnsureSchemaAsync(cancellationToken).ConfigureAwait(false);
            await using var connection = SqliteStoreHelper.CreateConnection(_configuration);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            await connection.ExecuteAsync(new CommandDefinition(
                """
                INSERT INTO PmTasks(Id, Name, DeviceId, IntervalTicks, LastPerformedAt, DueAt, Enabled)
                VALUES(@Id, @Name, @DeviceId, @IntervalTicks, @LastPerformedAt, @DueAt, @Enabled)
                ON CONFLICT(Id) DO UPDATE SET
                    Name = excluded.Name,
                    DeviceId = excluded.DeviceId,
                    IntervalTicks = excluded.IntervalTicks,
                    LastPerformedAt = excluded.LastPerformedAt,
                    DueAt = excluded.DueAt,
                    Enabled = excluded.Enabled;
                """,
                new
                {
                    task.Id,
                    Name = task.Name ?? string.Empty,
                    task.DeviceId,
                    IntervalTicks = task.Interval.Ticks,
                    LastPerformedAt = FormatNullable(task.LastPerformedAt),
                    DueAt = FormatNullable(task.DueAt),
                    Enabled = task.Enabled ? 1 : 0
                },
                cancellationToken: cancellationToken)).ConfigureAwait(false);
            return Result.Ok();
        }
        catch (Exception exception)
        {
            return LogAndFail("保存维护任务失败", exception);
        }
    }

    /// <summary>记录一次维护执行，并顺延任务的下次到期时间。</summary>
    public async Task<Result> RecordMaintenanceAsync(PmRecord record, CancellationToken cancellationToken = default)
    {
        if (record is null || string.IsNullOrWhiteSpace(record.Id) || string.IsNullOrWhiteSpace(record.TaskId))
        {
            return Result.Fail("维护记录编号与任务编号不能为空。", "PM_RECORD_ID_EMPTY");
        }

        try
        {
            await EnsureSchemaAsync(cancellationToken).ConfigureAwait(false);
            await using var connection = SqliteStoreHelper.CreateConnection(_configuration);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var transaction = connection.BeginTransaction();
            await connection.ExecuteAsync(new CommandDefinition(
                """
                INSERT INTO PmRecords(Id, TaskId, DeviceId, PerformedAt, PerformedBy, Success, Notes)
                VALUES(@Id, @TaskId, @DeviceId, @PerformedAt, @PerformedBy, @Success, @Notes);
                """,
                new
                {
                    record.Id,
                    record.TaskId,
                    record.DeviceId,
                    PerformedAt = SqliteStoreHelper.FormatTimestamp(record.PerformedAt),
                    PerformedBy = record.PerformedBy ?? string.Empty,
                    Success = record.Success ? 1 : 0,
                    record.Notes
                },
                transaction: transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false);

            var row = await connection.QuerySingleOrDefaultAsync<PmTaskRow>(new CommandDefinition(
                $"SELECT {TaskColumns} FROM PmTasks WHERE Id = @Id LIMIT 1;",
                new { Id = record.TaskId },
                transaction: transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false);

            if (row is not null)
            {
                var task = ToTask(row);
                var performedAt = record.PerformedAt.ToUniversalTime();
                await connection.ExecuteAsync(new CommandDefinition(
                    "UPDATE PmTasks SET LastPerformedAt = @LastPerformedAt, DueAt = @DueAt WHERE Id = @Id;",
                    new
                    {
                        Id = record.TaskId,
                        LastPerformedAt = SqliteStoreHelper.FormatTimestamp(performedAt),
                        DueAt = SqliteStoreHelper.FormatTimestamp(performedAt + task.Interval)
                    },
                    transaction: transaction,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);
            }

            transaction.Commit();
            return Result.Ok();
        }
        catch (Exception exception)
        {
            return LogAndFail("记录维护执行失败", exception);
        }
    }

    /// <summary>按任务编号查询维护执行记录。</summary>
    public async Task<Result<IReadOnlyList<PmRecord>>> GetRecordsAsync(string taskId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(taskId))
        {
            return Result<IReadOnlyList<PmRecord>>.Fail("维护任务编号不能为空。", "PM_TASK_ID_EMPTY");
        }

        try
        {
            await EnsureSchemaAsync(cancellationToken).ConfigureAwait(false);
            await using var connection = SqliteStoreHelper.CreateConnection(_configuration);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            var rows = await connection.QueryAsync<PmRecordRow>(new CommandDefinition(
                $"SELECT {RecordColumns} FROM PmRecords WHERE TaskId = @TaskId ORDER BY PerformedAt DESC;",
                new { TaskId = taskId },
                cancellationToken: cancellationToken)).ConfigureAwait(false);

            var records = rows.Select(row => new PmRecord
            {
                Id = row.Id,
                TaskId = row.TaskId,
                DeviceId = row.DeviceId,
                PerformedAt = SqliteStoreHelper.ParseTimestamp(row.PerformedAt),
                PerformedBy = row.PerformedBy,
                Success = row.Success != 0,
                Notes = row.Notes
            }).ToList();

            return Result<IReadOnlyList<PmRecord>>.Ok(records);
        }
        catch (Exception exception)
        {
            return LogAndFail<IReadOnlyList<PmRecord>>("查询维护记录失败", exception);
        }
    }

    private async Task EnsureSchemaAsync(CancellationToken cancellationToken)
    {
        if (_configuration.InitializeSchema)
        {
            await SqliteStoreHelper.EnsureSchemaAsync(_configuration, _logger, cancellationToken).ConfigureAwait(false);
        }
    }

    private static string? FormatNullable(DateTimeOffset? value) =>
        value.HasValue ? SqliteStoreHelper.FormatTimestamp(value.Value) : null;

    private static PmTask ToTask(PmTaskRow row) => new()
    {
        Id = row.Id,
        Name = row.Name,
        DeviceId = row.DeviceId,
        Interval = TimeSpan.FromTicks(row.IntervalTicks),
        LastPerformedAt = ParseNullable(row.LastPerformedAt),
        DueAt = ParseNullable(row.DueAt),
        Enabled = row.Enabled != 0
    };

    private static DateTimeOffset? ParseNullable(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : SqliteStoreHelper.ParseTimestamp(value);

    private Result LogAndFail(string message, Exception exception)
    {
        _logger?.Log(LogLevel.Error, $"{message}：{exception.Message}", exception, source: nameof(SqlitePmStore));
        return Result.Fail($"{message}：{exception.Message}", "PM_STORE_ERROR");
    }

    private Result<T> LogAndFail<T>(string message, Exception exception)
    {
        _logger?.Log(LogLevel.Error, $"{message}：{exception.Message}", exception, source: nameof(SqlitePmStore));
        return Result<T>.Fail($"{message}：{exception.Message}", "PM_STORE_ERROR");
    }
}

/// <summary>维护任务行的持久化映射。</summary>
internal sealed class PmTaskRow
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? DeviceId { get; set; }
    public long IntervalTicks { get; set; }
    public string? LastPerformedAt { get; set; }
    public string? DueAt { get; set; }
    public int Enabled { get; set; }
}

/// <summary>维护执行记录行的持久化映射。</summary>
internal sealed class PmRecordRow
{
    public string Id { get; set; } = string.Empty;
    public string TaskId { get; set; } = string.Empty;
    public string? DeviceId { get; set; }
    public string PerformedAt { get; set; } = string.Empty;
    public string PerformedBy { get; set; } = string.Empty;
    public int Success { get; set; }
    public string? Notes { get; set; }
}
