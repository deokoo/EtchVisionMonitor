using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;
using AutomationFramework.Core.Results;
using AutomationFramework.Core.Services;
using Dapper;

namespace AutomationFramework.Infrastructure.Data;

/// <summary>基于 SQLite 的配方存储；参数与步骤以 JSON 列保存。</summary>
public sealed class SqliteRecipeStore : IRecipeStore
{
    private const string SelectColumns = "Id, Name, Version, Status, ParametersJson, StepsJson, UpdatedAt, UpdatedBy";

    private readonly DatabaseConfiguration _configuration;
    private readonly IFrameworkLogger? _logger;

    /// <summary>初始化配方存储。</summary>
    /// <param name="configuration">数据库连接配置。</param>
    /// <param name="logger">可选框架日志。</param>
    public SqliteRecipeStore(DatabaseConfiguration configuration, IFrameworkLogger? logger = null)
    {
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        _logger = logger;
    }

    /// <summary>获取全部配方，按更新时间倒序。</summary>
    public async Task<Result<IReadOnlyList<Recipe>>> GetAllAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await EnsureSchemaAsync(cancellationToken).ConfigureAwait(false);
            await using var connection = SqliteStoreHelper.CreateConnection(_configuration);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            var rows = await connection.QueryAsync<RecipeRow>(new CommandDefinition(
                $"SELECT {SelectColumns} FROM Recipes ORDER BY UpdatedAt DESC;",
                cancellationToken: cancellationToken)).ConfigureAwait(false);
            return Result<IReadOnlyList<Recipe>>.Ok(rows.Select(ToRecipe).ToList());
        }
        catch (Exception exception)
        {
            return LogAndFail<IReadOnlyList<Recipe>>("查询配方列表失败", exception);
        }
    }

    /// <summary>按编号获取配方，不存在时返回失败结果。</summary>
    public async Task<Result<Recipe>> GetAsync(string recipeId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(recipeId))
        {
            return Result<Recipe>.Fail("配方编号不能为空。", "RECIPE_ID_EMPTY");
        }

        try
        {
            await EnsureSchemaAsync(cancellationToken).ConfigureAwait(false);
            await using var connection = SqliteStoreHelper.CreateConnection(_configuration);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            var row = await connection.QuerySingleOrDefaultAsync<RecipeRow>(new CommandDefinition(
                $"SELECT {SelectColumns} FROM Recipes WHERE Id = @Id LIMIT 1;",
                new { Id = recipeId },
                cancellationToken: cancellationToken)).ConfigureAwait(false);

            return row is null
                ? Result<Recipe>.Fail($"未找到配方“{recipeId}”。", "RECIPE_NOT_FOUND")
                : Result<Recipe>.Ok(ToRecipe(row));
        }
        catch (Exception exception)
        {
            return LogAndFail<Recipe>("读取配方失败", exception);
        }
    }

    /// <summary>新增或更新配方。</summary>
    public async Task<Result<Recipe>> SaveAsync(Recipe recipe, CancellationToken cancellationToken = default)
    {
        if (recipe is null || string.IsNullOrWhiteSpace(recipe.Id))
        {
            return Result<Recipe>.Fail("配方及编号不能为空。", "RECIPE_ID_EMPTY");
        }

        try
        {
            await EnsureSchemaAsync(cancellationToken).ConfigureAwait(false);
            await using var connection = SqliteStoreHelper.CreateConnection(_configuration);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            await connection.ExecuteAsync(new CommandDefinition(
                """
                INSERT INTO Recipes(Id, Name, Version, Status, ParametersJson, StepsJson, UpdatedAt, UpdatedBy)
                VALUES(@Id, @Name, @Version, @Status, @ParametersJson, @StepsJson, @UpdatedAt, @UpdatedBy)
                ON CONFLICT(Id) DO UPDATE SET
                    Name = excluded.Name,
                    Version = excluded.Version,
                    Status = excluded.Status,
                    ParametersJson = excluded.ParametersJson,
                    StepsJson = excluded.StepsJson,
                    UpdatedAt = excluded.UpdatedAt,
                    UpdatedBy = excluded.UpdatedBy;
                """,
                CreateParameters(recipe),
                cancellationToken: cancellationToken)).ConfigureAwait(false);
            return Result<Recipe>.Ok(recipe);
        }
        catch (Exception exception)
        {
            return LogAndFail<Recipe>("保存配方失败", exception);
        }
    }

    /// <summary>删除指定配方。</summary>
    public async Task<Result> DeleteAsync(string recipeId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(recipeId))
        {
            return Result.Fail("配方编号不能为空。", "RECIPE_ID_EMPTY");
        }

        try
        {
            await EnsureSchemaAsync(cancellationToken).ConfigureAwait(false);
            await using var connection = SqliteStoreHelper.CreateConnection(_configuration);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            var affected = await connection.ExecuteAsync(new CommandDefinition(
                "DELETE FROM Recipes WHERE Id = @Id;",
                new { Id = recipeId },
                cancellationToken: cancellationToken)).ConfigureAwait(false);

            return affected > 0
                ? Result.Ok()
                : Result.Fail($"未找到配方“{recipeId}”。", "RECIPE_NOT_FOUND");
        }
        catch (Exception exception)
        {
            return LogAndFail("删除配方失败", exception);
        }
    }

    /// <summary>激活配方：其余激活配方同时转为归档状态。</summary>
    public async Task<Result<Recipe>> ActivateAsync(string recipeId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(recipeId))
        {
            return Result<Recipe>.Fail("配方编号不能为空。", "RECIPE_ID_EMPTY");
        }

        try
        {
            await EnsureSchemaAsync(cancellationToken).ConfigureAwait(false);
            await using var connection = SqliteStoreHelper.CreateConnection(_configuration);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            await using var transaction = connection.BeginTransaction();
            var affected = await connection.ExecuteAsync(new CommandDefinition(
                """
                UPDATE Recipes
                SET Status = CASE WHEN Id = @Id THEN @Active ELSE @Archived END
                WHERE Id = @Id OR Status = @Active;
                """,
                new
                {
                    Id = recipeId,
                    Active = (int)RecipeStatus.Active,
                    Archived = (int)RecipeStatus.Archived
                },
                transaction: transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false);

            if (affected == 0)
            {
                return Result<Recipe>.Fail($"未找到配方“{recipeId}”。", "RECIPE_NOT_FOUND");
            }

            var row = await connection.QuerySingleOrDefaultAsync<RecipeRow>(new CommandDefinition(
                $"SELECT {SelectColumns} FROM Recipes WHERE Id = @Id LIMIT 1;",
                new { Id = recipeId },
                transaction: transaction,
                cancellationToken: cancellationToken)).ConfigureAwait(false);
            transaction.Commit();

            return row is null
                ? Result<Recipe>.Fail($"未找到配方“{recipeId}”。", "RECIPE_NOT_FOUND")
                : Result<Recipe>.Ok(ToRecipe(row));
        }
        catch (Exception exception)
        {
            return LogAndFail<Recipe>("激活配方失败", exception);
        }
    }

    /// <summary>获取当前处于激活状态的配方。</summary>
    public async Task<Result<Recipe?>> GetActiveAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            await EnsureSchemaAsync(cancellationToken).ConfigureAwait(false);
            await using var connection = SqliteStoreHelper.CreateConnection(_configuration);
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            var row = await connection.QuerySingleOrDefaultAsync<RecipeRow>(new CommandDefinition(
                $"SELECT {SelectColumns} FROM Recipes WHERE Status = @Status ORDER BY UpdatedAt DESC LIMIT 1;",
                new { Status = (int)RecipeStatus.Active },
                cancellationToken: cancellationToken)).ConfigureAwait(false);
            return Result<Recipe?>.Ok(row is null ? null : ToRecipe(row));
        }
        catch (Exception exception)
        {
            return LogAndFail<Recipe?>("读取激活配方失败", exception);
        }
    }

    private async Task EnsureSchemaAsync(CancellationToken cancellationToken)
    {
        if (_configuration.InitializeSchema)
        {
            await SqliteStoreHelper.EnsureSchemaAsync(_configuration, _logger, cancellationToken).ConfigureAwait(false);
        }
    }

    private static object CreateParameters(Recipe recipe) => new
    {
        recipe.Id,
        recipe.Name,
        recipe.Version,
        Status = (int)recipe.Status,
        ParametersJson = SqliteStoreHelper.ToJson(recipe.Parameters ?? Array.Empty<RecipeParameter>()),
        StepsJson = SqliteStoreHelper.ToJson(recipe.Steps ?? Array.Empty<RecipeStep>()),
        UpdatedAt = SqliteStoreHelper.FormatTimestamp(recipe.UpdatedAt),
        recipe.UpdatedBy
    };

    private static Recipe ToRecipe(RecipeRow row) => new()
    {
        Id = row.Id,
        Name = row.Name,
        Version = row.Version,
        Status = (RecipeStatus)row.Status,
        Parameters = SqliteStoreHelper.FromJson<List<RecipeParameter>>(row.ParametersJson)
                     ?? new List<RecipeParameter>(),
        Steps = SqliteStoreHelper.FromJson<List<RecipeStep>>(row.StepsJson)
                ?? new List<RecipeStep>(),
        UpdatedAt = SqliteStoreHelper.ParseTimestamp(row.UpdatedAt),
        UpdatedBy = row.UpdatedBy
    };

    private Result LogAndFail(string message, Exception exception)
    {
        _logger?.Log(LogLevel.Error, $"{message}：{exception.Message}", exception, source: nameof(SqliteRecipeStore));
        return Result.Fail($"{message}：{exception.Message}", "RECIPE_STORE_ERROR");
    }

    private Result<T> LogAndFail<T>(string message, Exception exception)
    {
        _logger?.Log(LogLevel.Error, $"{message}：{exception.Message}", exception, source: nameof(SqliteRecipeStore));
        return Result<T>.Fail($"{message}：{exception.Message}", "RECIPE_STORE_ERROR");
    }
}

/// <summary>配方行的持久化映射。</summary>
internal sealed class RecipeRow
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string? Version { get; set; }
    public int Status { get; set; }
    public string ParametersJson { get; set; } = string.Empty;
    public string StepsJson { get; set; } = string.Empty;
    public string UpdatedAt { get; set; } = string.Empty;
    public string? UpdatedBy { get; set; }
}
