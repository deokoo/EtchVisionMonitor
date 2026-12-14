using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Services;
using Dapper;
using Microsoft.Data.Sqlite;

namespace AutomationFramework.Infrastructure.Data;

/// <summary>
/// SQLite 存储公共辅助类：架构创建、连接构造、JSON 与时间格式化。
/// </summary>
internal static class SqliteStoreHelper
{
    /// <summary>全部业务表与常用索引的建表脚本。</summary>
    private const string SchemaSql = """
        CREATE TABLE IF NOT EXISTS DataRecords (
            Id INTEGER PRIMARY KEY AUTOINCREMENT,
            Category TEXT NOT NULL,
            Timestamp TEXT NOT NULL,
            ValuesJson TEXT NOT NULL,
            TagsJson TEXT NOT NULL
        );
        CREATE INDEX IF NOT EXISTS IX_DataRecords_Category_Timestamp ON DataRecords(Category, Timestamp);

        CREATE TABLE IF NOT EXISTS Recipes (
            Id TEXT PRIMARY KEY,
            Name TEXT NOT NULL,
            Version TEXT,
            Status INTEGER NOT NULL,
            ParametersJson TEXT NOT NULL,
            StepsJson TEXT NOT NULL,
            UpdatedAt TEXT NOT NULL,
            UpdatedBy TEXT
        );

        CREATE TABLE IF NOT EXISTS Alarms (
            Id TEXT PRIMARY KEY,
            Code TEXT NOT NULL,
            Message TEXT NOT NULL,
            Level INTEGER NOT NULL,
            State INTEGER NOT NULL,
            Source TEXT,
            DeviceId TEXT,
            RaisedAt TEXT NOT NULL,
            AcknowledgedAt TEXT,
            ClearedAt TEXT,
            AcknowledgedBy TEXT
        );
        CREATE INDEX IF NOT EXISTS IX_Alarms_RaisedAt ON Alarms(RaisedAt);

        CREATE TABLE IF NOT EXISTS AuditEntries (
            Id INTEGER PRIMARY KEY AUTOINCREMENT,
            User TEXT NOT NULL,
            Action TEXT NOT NULL,
            Target TEXT NOT NULL,
            Details TEXT,
            Timestamp TEXT NOT NULL
        );
        CREATE INDEX IF NOT EXISTS IX_AuditEntries_Timestamp ON AuditEntries(Timestamp);

        CREATE TABLE IF NOT EXISTS PmTasks (
            Id TEXT PRIMARY KEY,
            Name TEXT NOT NULL,
            DeviceId TEXT,
            IntervalTicks INTEGER NOT NULL,
            LastPerformedAt TEXT,
            DueAt TEXT,
            Enabled INTEGER NOT NULL
        );

        CREATE TABLE IF NOT EXISTS PmRecords (
            Id TEXT PRIMARY KEY,
            TaskId TEXT NOT NULL,
            DeviceId TEXT,
            PerformedAt TEXT NOT NULL,
            PerformedBy TEXT NOT NULL,
            Success INTEGER NOT NULL,
            Notes TEXT
        );
        CREATE INDEX IF NOT EXISTS IX_PmRecords_TaskId ON PmRecords(TaskId);

        CREATE TABLE IF NOT EXISTS Users (
            Id TEXT PRIMARY KEY,
            UserName TEXT NOT NULL UNIQUE,
            DisplayName TEXT NOT NULL,
            Permission INTEGER NOT NULL,
            PasswordHash TEXT NOT NULL
        );
        """;

    /// <summary>演示用户定义，与 UserSession 的内置账号保持一致。</summary>
    private static readonly (string UserName, string Password, string DisplayName, PermissionLevel Permission)[] DemoUsers =
    {
        ("admin", "admin", "系统管理员", PermissionLevel.Administrator),
        ("operator", "operator", "操作员", PermissionLevel.Operator),
        ("engineer", "engineer", "工程师", PermissionLevel.Engineer)
    };

    private static readonly object SchemaGate = new();
    private static readonly HashSet<string> InitializedConnections = new(StringComparer.Ordinal);

    /// <summary>JSON 序列化选项：属性名小驼峰，反序列化大小写不敏感。</summary>
    internal static JsonSerializerOptions JsonOptions { get; } = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = false
    };

    /// <summary>根据配置创建连接，并尽可能为数据库文件创建所在目录。</summary>
    internal static SqliteConnection CreateConnection(DatabaseConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var connectionString = string.IsNullOrWhiteSpace(configuration.ConnectionString)
            ? "Data Source=automation.db"
            : configuration.ConnectionString;

        TryCreateDatabaseDirectory(connectionString);
        return new SqliteConnection(connectionString);
    }

    /// <summary>确保表结构存在；force 为 true 时忽略缓存，直接执行建表脚本。</summary>
    internal static async Task EnsureSchemaAsync(
        DatabaseConfiguration configuration,
        IFrameworkLogger? logger,
        CancellationToken cancellationToken,
        bool force = false)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        var key = configuration.ConnectionString ?? string.Empty;
        if (!force)
        {
            lock (SchemaGate)
            {
                if (InitializedConnections.Contains(key))
                {
                    return;
                }
            }
        }

        await using var connection = CreateConnection(configuration);
        await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(SchemaSql, cancellationToken: cancellationToken))
            .ConfigureAwait(false);

        foreach (var user in DemoUsers)
        {
            await connection.ExecuteAsync(new CommandDefinition(
                    """
                    INSERT OR IGNORE INTO Users(Id, UserName, DisplayName, Permission, PasswordHash)
                    VALUES(@Id, @UserName, @DisplayName, @Permission, @PasswordHash);
                    """,
                    new
                    {
                        Id = $"demo-{user.UserName}",
                        user.UserName,
                        user.DisplayName,
                        Permission = (int)user.Permission,
                        PasswordHash = HashPassword(user.Password)
                    },
                    cancellationToken: cancellationToken))
                .ConfigureAwait(false);
        }

        lock (SchemaGate)
        {
            InitializedConnections.Add(key);
        }

        logger?.Log(LogLevel.Debug, "SQLite 表结构已就绪。", source: nameof(SqliteStoreHelper));
    }

    /// <summary>把时间统一转换为 UTC 的 ISO 字符串，便于按字典序比较。</summary>
    internal static string FormatTimestamp(DateTimeOffset value) =>
        value.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    /// <summary>解析数据库中保存的 ISO 时间字符串。</summary>
    internal static DateTimeOffset ParseTimestamp(string? value) =>
        DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed)
            ? parsed.ToUniversalTime()
            : DateTimeOffset.MinValue;

    /// <summary>序列化为 JSON 字符串。</summary>
    internal static string ToJson<T>(T value) => JsonSerializer.Serialize(value, JsonOptions);

    /// <summary>从 JSON 字符串反序列化，失败时返回默认值。</summary>
    internal static T? FromJson<T>(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return default;
        }

        try
        {
            return JsonSerializer.Deserialize<T>(json, JsonOptions);
        }
        catch (JsonException)
        {
            return default;
        }
    }

    /// <summary>计算演示用户密码摘要，避免数据库中直接保存明文。</summary>
    private static string HashPassword(string password) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(password)));

    private static void TryCreateDatabaseDirectory(string connectionString)
    {
        try
        {
            var dataSource = new SqliteConnectionStringBuilder(connectionString).DataSource;
            if (string.IsNullOrWhiteSpace(dataSource) ||
                string.Equals(dataSource, ":memory:", StringComparison.OrdinalIgnoreCase) ||
                dataSource.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            var directory = Path.GetDirectoryName(Path.GetFullPath(dataSource));
            if (!string.IsNullOrEmpty(directory))
            {
                Directory.CreateDirectory(directory);
            }
        }
        catch (Exception)
        {
            // 目录创建失败时仍继续尝试连接，由具体存储操作返回失败结果。
        }
    }
}
