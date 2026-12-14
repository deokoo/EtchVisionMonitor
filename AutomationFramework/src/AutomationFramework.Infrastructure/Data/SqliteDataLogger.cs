using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;
using AutomationFramework.Core.Results;
using AutomationFramework.Core.Services;
using Dapper;

namespace AutomationFramework.Infrastructure.Data;

/// <summary>基于 SQLite + Dapper 的结构化数据存储。</summary>
public sealed class SqliteDataLogger : IDataLogger
{
    private readonly DatabaseConfiguration _configuration;
    private readonly IFrameworkLogger? _logger;

    /// <summary>初始化数据日志存储。</summary>
    /// <param name="configuration">数据库连接配置。</param>
    /// <param name="logger">可选框架日志。</param>
    public SqliteDataLogger(DatabaseConfiguration configuration, IFrameworkLogger? logger = null)
    {
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        _logger = logger;
    }

    /// <summary>写入单条采集数据，字典参数序列化为 JSON 字符串。</summary>
    public async Task<Result> WriteAsync(DataRecord record, CancellationToken cancellationToken = default)
    {
        if (record is null)
        {
            return Result.Fail("数据记录不能为空。", "DATA_RECORD_NULL");
        }

        try
        {
            await EnsureSchemaAsync(cancellationToken).ConfigureAwait(false);
            await using var connection = SqliteStoreHelper.CreateConnection(_configuration);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            await connection.ExecuteAsync(new CommandDefinition(
                "INSERT INTO DataRecords(Category, Timestamp, ValuesJson, TagsJson) VALUES(@Category, @Timestamp, @ValuesJson, @TagsJson);",
                CreateParameters(record),
                cancellationToken: cancellationToken)).ConfigureAwait(false);
            return Result.Ok();
        }
        catch (Exception exception)
        {
            return LogAndFail("写入采集数据失败", exception);
        }
    }

    /// <summary>批量写入采集数据，所有记录在同一事务内提交。</summary>
    public async Task<Result> WriteRangeAsync(IEnumerable<DataRecord> records, CancellationToken cancellationToken = default)
    {
        if (records is null)
        {
            return Result.Fail("数据记录集合不能为空。", "DATA_RECORD_NULL");
        }

        try
        {
            var items = records.Where(item => item is not null).ToList();
            if (items.Count == 0)
            {
                return Result.Ok();
            }

            await EnsureSchemaAsync(cancellationToken).ConfigureAwait(false);
            await using var connection = SqliteStoreHelper.CreateConnection(_configuration);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var transaction = connection.BeginTransaction();
            foreach (var item in items)
            {
                await connection.ExecuteAsync(new CommandDefinition(
                    "INSERT INTO DataRecords(Category, Timestamp, ValuesJson, TagsJson) VALUES(@Category, @Timestamp, @ValuesJson, @TagsJson);",
                    CreateParameters(item),
                    transaction: transaction,
                    cancellationToken: cancellationToken)).ConfigureAwait(false);
            }

            transaction.Commit();
            return Result.Ok();
        }
        catch (Exception exception)
        {
            return LogAndFail("批量写入采集数据失败", exception);
        }
    }

    /// <summary>按分类和时间区间查询采集数据；category 传空字符串表示不限制分类。</summary>
    public async Task<Result<IReadOnlyList<DataRecord>>> QueryAsync(
        string category,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken = default)
    {
        try
        {
            await EnsureSchemaAsync(cancellationToken).ConfigureAwait(false);
            await using var connection = SqliteStoreHelper.CreateConnection(_configuration);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            var rows = await connection.QueryAsync<DataRecordRow>(new CommandDefinition(
                """
                SELECT Category, Timestamp, ValuesJson, TagsJson
                FROM DataRecords
                WHERE (@Category = '' OR Category = @Category)
                  AND Timestamp >= @From AND Timestamp <= @To
                ORDER BY Timestamp;
                """,
                new
                {
                    Category = category ?? string.Empty,
                    From = SqliteStoreHelper.FormatTimestamp(from),
                    To = SqliteStoreHelper.FormatTimestamp(to)
                },
                cancellationToken: cancellationToken)).ConfigureAwait(false);

            var result = rows.Select(row => new DataRecord
            {
                Category = row.Category,
                Timestamp = SqliteStoreHelper.ParseTimestamp(row.Timestamp),
                Values = SqliteStoreHelper.FromJson<Dictionary<string, double>>(row.ValuesJson)
                         ?? new Dictionary<string, double>(),
                Tags = SqliteStoreHelper.FromJson<Dictionary<string, string?>>(row.TagsJson)
                       ?? new Dictionary<string, string?>()
            }).ToList();

            return Result<IReadOnlyList<DataRecord>>.Ok(result);
        }
        catch (Exception exception)
        {
            return LogAndFail<IReadOnlyList<DataRecord>>("查询采集数据失败", exception);
        }
    }

    private async Task EnsureSchemaAsync(CancellationToken cancellationToken)
    {
        if (_configuration.InitializeSchema)
        {
            await SqliteStoreHelper.EnsureSchemaAsync(_configuration, _logger, cancellationToken).ConfigureAwait(false);
        }
    }

    private static object CreateParameters(DataRecord record) => new
    {
        record.Category,
        Timestamp = SqliteStoreHelper.FormatTimestamp(record.Timestamp),
        ValuesJson = SqliteStoreHelper.ToJson(record.Values ?? new Dictionary<string, double>()),
        TagsJson = SqliteStoreHelper.ToJson(record.Tags ?? new Dictionary<string, string?>())
    };

    private Result LogAndFail(string message, Exception exception)
    {
        _logger?.Log(LogLevel.Error, $"{message}：{exception.Message}", exception, source: nameof(SqliteDataLogger));
        return Result.Fail($"{message}：{exception.Message}", "DATA_WRITE_FAILED");
    }

    private Result<T> LogAndFail<T>(string message, Exception exception)
    {
        _logger?.Log(LogLevel.Error, $"{message}：{exception.Message}", exception, source: nameof(SqliteDataLogger));
        return Result<T>.Fail($"{message}：{exception.Message}", "DATA_QUERY_FAILED");
    }
}

/// <summary>采集数据行的持久化映射。</summary>
internal sealed class DataRecordRow
{
    public string Category { get; set; } = string.Empty;
    public string Timestamp { get; set; } = string.Empty;
    public string ValuesJson { get; set; } = string.Empty;
    public string TagsJson { get; set; } = string.Empty;
}
