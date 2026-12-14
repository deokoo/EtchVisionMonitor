using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;
using AutomationFramework.Core.Results;
using AutomationFramework.Core.Services;
using Dapper;

namespace AutomationFramework.Infrastructure.Data;

/// <summary>基于 SQLite 的报警接收、确认与查询服务。</summary>
public sealed class SqliteAlarmSink : IAlarmSink
{
    private const string SelectColumns =
        "Id, Code, Message, Level, State, Source, DeviceId, RaisedAt, AcknowledgedAt, ClearedAt, AcknowledgedBy";

    private readonly DatabaseConfiguration _configuration;
    private readonly IFrameworkLogger? _logger;

    /// <summary>初始化报警存储。</summary>
    /// <param name="configuration">数据库连接配置。</param>
    /// <param name="logger">可选框架日志。</param>
    public SqliteAlarmSink(DatabaseConfiguration configuration, IFrameworkLogger? logger = null)
    {
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        _logger = logger;
    }

    /// <summary>报警发生变化（产生、确认、清除）时触发。</summary>
    public event EventHandler<AlarmEvent>? AlarmChanged;

    /// <summary>记录一条新报警，编号为空时自动生成。</summary>
    public async Task<Result> RaiseAsync(AlarmEvent alarm, CancellationToken cancellationToken = default)
    {
        if (alarm is null)
        {
            return Result.Fail("报警事件不能为空。", "ALARM_NULL");
        }

        try
        {
            var raisedAt = alarm.RaisedAt == default ? DateTimeOffset.UtcNow : alarm.RaisedAt.ToUniversalTime();
            var stored = new AlarmEvent
            {
                Id = string.IsNullOrWhiteSpace(alarm.Id) ? Guid.NewGuid().ToString("N") : alarm.Id,
                Code = alarm.Code ?? string.Empty,
                Message = alarm.Message ?? string.Empty,
                Level = alarm.Level,
                State = AlarmState.Active,
                Source = alarm.Source,
                DeviceId = alarm.DeviceId,
                RaisedAt = raisedAt,
                AcknowledgedAt = null,
                ClearedAt = null,
                AcknowledgedBy = null
            };

            await EnsureSchemaAsync(cancellationToken).ConfigureAwait(false);
            await using var connection = SqliteStoreHelper.CreateConnection(_configuration);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            await connection.ExecuteAsync(new CommandDefinition(
                """
                INSERT INTO Alarms(Id, Code, Message, Level, State, Source, DeviceId,
                                   RaisedAt, AcknowledgedAt, ClearedAt, AcknowledgedBy)
                VALUES(@Id, @Code, @Message, @Level, @State, @Source, @DeviceId,
                       @RaisedAt, @AcknowledgedAt, @ClearedAt, @AcknowledgedBy);
                """,
                CreateParameters(stored),
                cancellationToken: cancellationToken)).ConfigureAwait(false);

            RaiseAlarmChanged(stored);
            return Result.Ok();
        }
        catch (Exception exception)
        {
            return LogAndFail("记录报警失败", exception);
        }
    }

    /// <summary>确认指定报警。</summary>
    public async Task<Result> AcknowledgeAsync(string alarmId, string user, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(alarmId))
        {
            return Result.Fail("报警编号不能为空。", "ALARM_ID_EMPTY");
        }

        try
        {
            await EnsureSchemaAsync(cancellationToken).ConfigureAwait(false);
            await using var connection = SqliteStoreHelper.CreateConnection(_configuration);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            var row = await GetRowAsync(connection, alarmId, cancellationToken).ConfigureAwait(false);
            if (row is null)
            {
                return Result.Fail($"未找到报警“{alarmId}”。", "ALARM_NOT_FOUND");
            }

            var current = ToAlarm(row);
            var stored = new AlarmEvent
            {
                Id = current.Id,
                Code = current.Code,
                Message = current.Message,
                Level = current.Level,
                State = AlarmState.Acknowledged,
                Source = current.Source,
                DeviceId = current.DeviceId,
                RaisedAt = current.RaisedAt,
                AcknowledgedAt = DateTimeOffset.UtcNow,
                ClearedAt = current.ClearedAt,
                AcknowledgedBy = string.IsNullOrWhiteSpace(user) ? current.AcknowledgedBy : user
            };

            await connection.ExecuteAsync(new CommandDefinition(
                """
                UPDATE Alarms SET State = @State, AcknowledgedAt = @AcknowledgedAt,
                                   AcknowledgedBy = @AcknowledgedBy
                WHERE Id = @Id;
                """,
                new
                {
                    stored.Id,
                    State = (int)stored.State,
                    AcknowledgedAt = stored.AcknowledgedAt.HasValue
                        ? SqliteStoreHelper.FormatTimestamp(stored.AcknowledgedAt.Value)
                        : null,
                    stored.AcknowledgedBy
                },
                cancellationToken: cancellationToken)).ConfigureAwait(false);

            RaiseAlarmChanged(stored);
            return Result.Ok();
        }
        catch (Exception exception)
        {
            return LogAndFail("确认报警失败", exception);
        }
    }

    /// <summary>清除指定报警；user 为空时保留原确认人。</summary>
    public async Task<Result> ClearAsync(string alarmId, string? user = null, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(alarmId))
        {
            return Result.Fail("报警编号不能为空。", "ALARM_ID_EMPTY");
        }

        try
        {
            await EnsureSchemaAsync(cancellationToken).ConfigureAwait(false);
            await using var connection = SqliteStoreHelper.CreateConnection(_configuration);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            var row = await GetRowAsync(connection, alarmId, cancellationToken).ConfigureAwait(false);
            if (row is null)
            {
                return Result.Fail($"未找到报警“{alarmId}”。", "ALARM_NOT_FOUND");
            }

            var current = ToAlarm(row);
            var clearedAt = DateTimeOffset.UtcNow;
            var acknowledgedBy = string.IsNullOrWhiteSpace(user) ? current.AcknowledgedBy : user;
            var stored = new AlarmEvent
            {
                Id = current.Id,
                Code = current.Code,
                Message = current.Message,
                Level = current.Level,
                State = AlarmState.Cleared,
                Source = current.Source,
                DeviceId = current.DeviceId,
                RaisedAt = current.RaisedAt,
                AcknowledgedAt = current.AcknowledgedAt ?? (acknowledgedBy is null ? null : clearedAt),
                ClearedAt = clearedAt,
                AcknowledgedBy = acknowledgedBy
            };

            await connection.ExecuteAsync(new CommandDefinition(
                """
                UPDATE Alarms SET State = @State, ClearedAt = @ClearedAt,
                                   AcknowledgedAt = @AcknowledgedAt, AcknowledgedBy = @AcknowledgedBy
                WHERE Id = @Id;
                """,
                new
                {
                    stored.Id,
                    State = (int)stored.State,
                    ClearedAt = SqliteStoreHelper.FormatTimestamp(clearedAt),
                    AcknowledgedAt = stored.AcknowledgedAt.HasValue
                        ? SqliteStoreHelper.FormatTimestamp(stored.AcknowledgedAt.Value)
                        : null,
                    stored.AcknowledgedBy
                },
                cancellationToken: cancellationToken)).ConfigureAwait(false);

            RaiseAlarmChanged(stored);
            return Result.Ok();
        }
        catch (Exception exception)
        {
            return LogAndFail("清除报警失败", exception);
        }
    }

    /// <summary>获取所有未清除的报警。</summary>
    public async Task<Result<IReadOnlyList<AlarmEvent>>> GetActiveAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await EnsureSchemaAsync(cancellationToken).ConfigureAwait(false);
            await using var connection = SqliteStoreHelper.CreateConnection(_configuration);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            var rows = await connection.QueryAsync<AlarmRow>(new CommandDefinition(
                $"SELECT {SelectColumns} FROM Alarms WHERE State <> @Cleared ORDER BY RaisedAt DESC;",
                new { Cleared = (int)AlarmState.Cleared },
                cancellationToken: cancellationToken)).ConfigureAwait(false);
            return Result<IReadOnlyList<AlarmEvent>>.Ok(rows.Select(ToAlarm).ToList());
        }
        catch (Exception exception)
        {
            return LogAndFail<IReadOnlyList<AlarmEvent>>("查询活动报警失败", exception);
        }
    }

    /// <summary>按发生时间区间查询报警历史。</summary>
    public async Task<Result<IReadOnlyList<AlarmEvent>>> QueryAsync(
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await EnsureSchemaAsync(cancellationToken).ConfigureAwait(false);
            await using var connection = SqliteStoreHelper.CreateConnection(_configuration);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            var rows = await connection.QueryAsync<AlarmRow>(new CommandDefinition(
                $"SELECT {SelectColumns} FROM Alarms WHERE RaisedAt >= @From AND RaisedAt <= @To ORDER BY RaisedAt;",
                new
                {
                    From = SqliteStoreHelper.FormatTimestamp(from),
                    To = SqliteStoreHelper.FormatTimestamp(to)
                },
                cancellationToken: cancellationToken)).ConfigureAwait(false);
            return Result<IReadOnlyList<AlarmEvent>>.Ok(rows.Select(ToAlarm).ToList());
        }
        catch (Exception exception)
        {
            return LogAndFail<IReadOnlyList<AlarmEvent>>("查询报警历史失败", exception);
        }
    }

    private static async Task<AlarmRow?> GetRowAsync(
        Microsoft.Data.Sqlite.SqliteConnection connection,
        string alarmId,
        CancellationToken cancellationToken) =>
        await connection.QuerySingleOrDefaultAsync<AlarmRow>(new CommandDefinition(
            $"SELECT {SelectColumns} FROM Alarms WHERE Id = @Id LIMIT 1;",
            new { Id = alarmId },
            cancellationToken: cancellationToken)).ConfigureAwait(false);

    private async Task EnsureSchemaAsync(CancellationToken cancellationToken)
    {
        if (_configuration.InitializeSchema)
        {
            await SqliteStoreHelper.EnsureSchemaAsync(_configuration, _logger, cancellationToken).ConfigureAwait(false);
        }
    }

    private void RaiseAlarmChanged(AlarmEvent alarm)
    {
        try
        {
            AlarmChanged?.Invoke(this, alarm);
        }
        catch (Exception exception)
        {
            _logger?.Log(LogLevel.Warning, $"报警事件订阅者抛出异常：{exception.Message}", exception, source: nameof(SqliteAlarmSink));
        }
    }

    private static object CreateParameters(AlarmEvent alarm) => new
    {
        alarm.Id,
        alarm.Code,
        alarm.Message,
        Level = (int)alarm.Level,
        State = (int)alarm.State,
        alarm.Source,
        alarm.DeviceId,
        RaisedAt = SqliteStoreHelper.FormatTimestamp(alarm.RaisedAt),
        AcknowledgedAt = alarm.AcknowledgedAt.HasValue
            ? SqliteStoreHelper.FormatTimestamp(alarm.AcknowledgedAt.Value)
            : null,
        ClearedAt = alarm.ClearedAt.HasValue ? SqliteStoreHelper.FormatTimestamp(alarm.ClearedAt.Value) : null,
        alarm.AcknowledgedBy
    };

    private static AlarmEvent ToAlarm(AlarmRow row) => new()
    {
        Id = row.Id,
        Code = row.Code,
        Message = row.Message,
        Level = (AlarmLevel)row.Level,
        State = (AlarmState)row.State,
        Source = row.Source,
        DeviceId = row.DeviceId,
        RaisedAt = SqliteStoreHelper.ParseTimestamp(row.RaisedAt),
        AcknowledgedAt = ParseNullable(row.AcknowledgedAt),
        ClearedAt = ParseNullable(row.ClearedAt),
        AcknowledgedBy = row.AcknowledgedBy
    };

    private static DateTimeOffset? ParseNullable(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : SqliteStoreHelper.ParseTimestamp(value);

    private Result LogAndFail(string message, Exception exception)
    {
        _logger?.Log(LogLevel.Error, $"{message}：{exception.Message}", exception, source: nameof(SqliteAlarmSink));
        return Result.Fail($"{message}：{exception.Message}", "ALARM_STORE_ERROR");
    }

    private Result<T> LogAndFail<T>(string message, Exception exception)
    {
        _logger?.Log(LogLevel.Error, $"{message}：{exception.Message}", exception, source: nameof(SqliteAlarmSink));
        return Result<T>.Fail($"{message}：{exception.Message}", "ALARM_STORE_ERROR");
    }
}

/// <summary>报警行的持久化映射。</summary>
internal sealed class AlarmRow
{
    public string Id { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public string Message { get; set; } = string.Empty;
    public int Level { get; set; }
    public int State { get; set; }
    public string? Source { get; set; }
    public string? DeviceId { get; set; }
    public string RaisedAt { get; set; } = string.Empty;
    public string? AcknowledgedAt { get; set; }
    public string? ClearedAt { get; set; }
    public string? AcknowledgedBy { get; set; }
}
