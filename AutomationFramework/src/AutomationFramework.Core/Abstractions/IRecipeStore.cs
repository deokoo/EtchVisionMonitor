using AutomationFramework.Core.Models;
using AutomationFramework.Core.Results;

namespace AutomationFramework.Core.Abstractions;

/// <summary>配方存储契约</summary>
public interface IRecipeStore
{
    Task<Result<IReadOnlyList<Recipe>>> GetAllAsync(CancellationToken cancellationToken = default);
    Task<Result<Recipe>> GetAsync(string recipeId, CancellationToken cancellationToken = default);
    Task<Result<Recipe>> SaveAsync(Recipe recipe, CancellationToken cancellationToken = default);
    Task<Result> DeleteAsync(string recipeId, CancellationToken cancellationToken = default);
    Task<Result<Recipe>> ActivateAsync(string recipeId, CancellationToken cancellationToken = default);
    Task<Result<Recipe?>> GetActiveAsync(CancellationToken cancellationToken = default);
}
