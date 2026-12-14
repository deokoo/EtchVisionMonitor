using AutomationFramework.Core.Enums;

namespace AutomationFramework.Core.Models;

/// <summary>配方参数</summary>
public sealed class RecipeParameter
{
    public string Name { get; init; } = string.Empty;
    public object? Value { get; init; }
    public string? Unit { get; init; }
    public string? Description { get; init; }
}

/// <summary>配方步骤</summary>
public sealed class RecipeStep
{
    public int Order { get; init; }
    public string Name { get; init; } = string.Empty;
    public string? Action { get; init; }
    public IReadOnlyDictionary<string, object?> Parameters { get; init; } = new Dictionary<string, object?>();
}

/// <summary>工艺配方</summary>
public sealed class Recipe
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string? Version { get; init; }
    public RecipeStatus Status { get; init; } = RecipeStatus.Draft;
    public IReadOnlyList<RecipeParameter> Parameters { get; init; } = Array.Empty<RecipeParameter>();
    public IReadOnlyList<RecipeStep> Steps { get; init; } = Array.Empty<RecipeStep>();
    public DateTimeOffset UpdatedAt { get; init; } = DateTimeOffset.Now;
    public string? UpdatedBy { get; init; }
}
