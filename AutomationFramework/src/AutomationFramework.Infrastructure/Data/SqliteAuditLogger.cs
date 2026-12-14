using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;
using AutomationFramework.Core.Results;
using AutomationFramework.Core.Services;
using Dapper;

namespace AutomationFramework.Infrastructure.Data;

/// <summary>基于 SQLite 的审计日志存储。</summary>
public sealed class SqliteAuditLogger : IAuditLogger
{
    private readonly DatabaseConfiguration _configuration;
    private readonly IFrameworkLogger? _logger;

    /// <summary>初始化审计日志存储。</summary>
    /// <param name="configuration">数据库连接配置。</param>
    /// <param name="logger">可选框架日志。</param>
    public SqliteAuditLogger(DatabaseConfiguration configuration, IFrameworkLogger? logger = null)
    {
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        _logger = logger;
    }

    /// <summary>追加一条审计记录。</summary>
    public async Task<Result> WriteAsync(AuditEntry entry, CancellationToken cancellationToken = default)
    {
        if (entry is null)
        {
            return Result.Fail("审计记录不能为空。", "AUDIT_ENTRY_NULL");
        }

        try
        {
            await EnsureSchemaAsync(cancellationToken).ConfigureAwait(false);
            await using var connection = SqliteStoreHelper.CreateConnection(_configuration);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            await connection.ExecuteAsync(new CommandDefinition(
                """
                INSERT INTO AuditEntries(User, Action, Target, Details, Timestamp)
                VALUES(@User, @Action, @Target, @Details, @Timestamp);
                """,
                new
                {
                    User = entry.User ?? string.Empty,
                    Action = entry.Action ?? string.Empty,
                    Target = entry.Target ?? string.Empty,
                    entry.Details,
                    Timestamp = SqliteStoreHelper.FormatTimestamp(entry.Timestamp)
                },
                cancellationToken: cancellationToken)).ConfigureAwait(false);
            return Result.Ok();
        }
        catch (Exception exception)
        {
            return LogAndFail("写入审计日志失败", exception);
        }
    }

    /// <summary>按时间区间查询审计记录，可选按用户过滤。</summary>
    public async Task<Result<IReadOnlyList<AuditEntry>>> QueryAsync(
        DateTimeOffset from,
        DateTimeOffset to,
        string? user = null,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await EnsureSchemaAsync(cancellationToken).ConfigureAwait(false);
            await using var connection = SqliteStoreHelper.CreateConnection(_configuration);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            var rows = await connection.QueryAsync<AuditEntryRow>(new CommandDefinition(
                """
                SELECT User, Action, Target, Details, Timestamp
                FROM AuditEntries
                WHERE Timestamp >= @From AND Timestamp <= @To
                  AND (@User IS NULL OR @User = '' OR User = @User)
                ORDER BY Timestamp;
                """,
                new
                {
                    From = SqliteStoreHelper.FormatTimestamp(from),
                    To = SqliteStoreHelper.FormatTimestamp(to),
                    User = user ?? string.Empty
                },
                cancellationToken: cancellationToken)).ConfigureAwait(false);

            var entries = rows.Select(row => new AuditEntry
            {
                User = row.User,
                Action = row.Action,
                Target = row.Target,
                Details = row.Details,
                Timestamp = SqliteStoreHelper.ParseTimestamp(row.Timestamp)
            }).ToList();

            return Result<IReadOnlyList<AuditEntry>>.Ok(entries);
        }
        catch (Exception exception)
        {
            return LogAndFail<IReadOnlyList<AuditEntry>>("查询审计日志失败", exception);
        }
    }

    private async Task EnsureSchemaAsync(CancellationToken cancellationToken)
    {
        if (_configuration.InitializeSchema)
        {
            await SqliteStoreHelper.EnsureSchemaAsync(_configuration, _logger, cancellationToken).ConfigureAwait(false);
        }
    }

    private Result LogAndFail(string message, Exception exception)
    {
        _logger?.Log(LogLevel.Error, $"{message}：{exception.Message}", exception, source: nameof(SqliteAuditLogger));
        return Result.Fail($"{message}：{exception.Message}", "AUDIT_STORE_ERROR");
    }

    private Result<T> LogAndFail<T>(string message, Exception exception)
    {
        _logger?.Log(LogLevel.Error, $"{message}：{exception.Message}", exception, source: nameof(SqliteAuditLogger));
        return Result<T>.Fail($"{message}：{exception.Message}", "AUDIT_STORE_ERROR");
    }
}

/// <summary>审计记录行的持久化映射。</summary>
internal sealed class AuditEntryRow
{
    public string User { get; set; } = string.Empty;
    public string Action { get; set; } = string.Empty;
    public string Target { get; set; } = string.Empty;
    public string? Details { get; set; }
    public string Timestamp { get; set; } = string.Empty;
}
