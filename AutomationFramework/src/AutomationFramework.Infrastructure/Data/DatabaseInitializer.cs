using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Services;

namespace AutomationFramework.Infrastructure.Data;

/// <summary>
/// 创建 automation.db 所需表结构并写入内置演示用户。
/// </summary>
public sealed class DatabaseInitializer
{
    private readonly DatabaseConfiguration _configuration;
    private readonly IFrameworkLogger? _logger;

    /// <summary>初始化数据库初始化器。</summary>
    /// <param name="configuration">数据库连接配置。</param>
    /// <param name="logger">可选框架日志。</param>
    public DatabaseInitializer(DatabaseConfiguration configuration, IFrameworkLogger? logger = null)
    {
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        _logger = logger;
    }

    /// <summary>异步创建或升级表结构；失败时记录日志，不向调用方抛出异常。</summary>
    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        try
        {
            await SqliteStoreHelper.EnsureSchemaAsync(_configuration, _logger, cancellationToken, force: true)
                .ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            _logger?.Log(LogLevel.Information, "数据库初始化已取消。", source: nameof(DatabaseInitializer));
        }
        catch (Exception exception)
        {
            _logger?.Log(LogLevel.Error, $"数据库初始化失败：{exception.Message}", exception, source: nameof(DatabaseInitializer));
        }
    }
}
