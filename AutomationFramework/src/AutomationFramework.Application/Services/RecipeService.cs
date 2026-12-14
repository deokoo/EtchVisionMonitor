using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Models;
using AutomationFramework.Core.Results;
using AutomationFramework.Core.Services;

namespace AutomationFramework.Application.Services;

/// <summary>配方业务服务：校验、保存、激活与审计</summary>
public sealed class RecipeService
{
    private readonly IRecipeStore _store;
    private readonly IAuditLogger? _auditLogger;
    private readonly IUserSession? _userSession;

    public RecipeService(IRecipeStore store, IAuditLogger? auditLogger = null, IUserSession? userSession = null)
    {
        _store = store;
        _auditLogger = auditLogger;
        _userSession = userSession;
    }

    public Task<Result<IReadOnlyList<Recipe>>> GetAllAsync(CancellationToken cancellationToken = default) =>
        _store.GetAllAsync(cancellationToken);

    public Task<Result<Recipe?>> GetActiveAsync(CancellationToken cancellationToken = default) =>
        _store.GetActiveAsync(cancellationToken);

    public async Task<Result<Recipe>> SaveAsync(Recipe recipe, CancellationToken cancellationToken = default)
    {
        var validation = Validate(recipe);
        if (!validation.IsSuccess)
        {
            return Result<Recipe>.Fail(validation.Message, validation.ErrorCode);
        }

        var result = await _store.SaveAsync(recipe, cancellationToken);
        if (result.IsSuccess)
        {
            await WriteAuditAsync($"保存配方 {recipe.Id}", recipe.Name, cancellationToken);
        }

        return result;
    }

    public async Task<Result<Recipe>> ActivateAsync(string recipeId, CancellationToken cancellationToken = default)
    {
        var result = await _store.ActivateAsync(recipeId, cancellationToken);
        if (result.IsSuccess)
        {
            await WriteAuditAsync("激活配方", recipeId, cancellationToken);
        }

        return result;
    }

    public async Task<Result> DeleteAsync(string recipeId, CancellationToken cancellationToken = default)
    {
        var result = await _store.DeleteAsync(recipeId, cancellationToken);
        if (result.IsSuccess)
        {
            await WriteAuditAsync("删除配方", recipeId, cancellationToken);
        }

        return result;
    }

    private static Result Validate(Recipe recipe)
    {
        if (string.IsNullOrWhiteSpace(recipe.Id))
        {
            return Result.Fail("配方编号不能为空", "RECIPE_ID_REQUIRED");
        }

        if (string.IsNullOrWhiteSpace(recipe.Name))
        {
            return Result.Fail("配方名称不能为空", "RECIPE_NAME_REQUIRED");
        }

        var duplicateOrders = recipe.Steps
            .GroupBy(step => step.Order)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToList();

        return duplicateOrders.Count == 0
            ? Result.Ok()
            : Result.Fail($"步骤序号重复：{string.Join(", ", duplicateOrders)}", "RECIPE_STEP_DUPLICATED");
    }

    private async Task WriteAuditAsync(string action, string target, CancellationToken cancellationToken)
    {
        if (_auditLogger is null)
        {
            return;
        }

        await _auditLogger.WriteAsync(new AuditEntry
        {
            User = _userSession?.CurrentUser?.UserName ?? "system",
            Action = action,
            Target = target,
            Timestamp = DateTimeOffset.Now
        }, cancellationToken);
    }
}
