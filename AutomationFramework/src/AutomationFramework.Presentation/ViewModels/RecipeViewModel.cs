using System.Collections.ObjectModel;
using AutomationFramework.Application.Services;
using AutomationFramework.Controls.Localization;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;
using AutomationFramework.Presentation.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AutomationFramework.Presentation.ViewModels;

/// <summary>配方管理视图模型：列表 + 可编辑表单，支持新建、保存、激活、删除。</summary>
public partial class RecipeViewModel : PageViewModelBase
{
    private readonly RecipeService _service;

    public RecipeViewModel(RecipeService service)
    {
        _service = service;
        Edit.ResetToTemplate();
    }

    public override string TitleKey => "Page.Recipe";

    public ObservableCollection<Recipe> Recipes { get; } = new();

    [ObservableProperty]
    private Recipe? selectedRecipe;

    [ObservableProperty]
    private RecipeEditViewModel edit = new();

    [ObservableProperty]
    private bool hasRecipes;

    [ObservableProperty]
    private string activeRecipeName = string.Empty;

    partial void OnSelectedRecipeChanged(Recipe? value)
    {
        if (value is not null)
        {
            Edit.Load(value);
        }
    }

    protected override async Task RefreshCoreAsync()
    {
        var result = await _service.GetAllAsync();
        if (!result.IsSuccess || result.Value is null)
        {
            SetMessage(result.Message, MessageType.Warning);
            return;
        }

        var previousId = SelectedRecipe?.Id;
        Recipes.Clear();
        foreach (var recipe in result.Value.OrderBy(recipe => recipe.Name, StringComparer.CurrentCulture))
        {
            Recipes.Add(recipe);
        }

        HasRecipes = Recipes.Count > 0;
        var active = await _service.GetActiveAsync();
        ActiveRecipeName = active.IsSuccess && active.Value is not null ? active.Value.Name : Loc.Instance["Recipe.NoActive"];

        // 优先恢复之前的选中项，其次选活动配方，最后选第一条：进入页面时始终有可查看/编辑的配方。
        var restored = Recipes.FirstOrDefault(recipe => string.Equals(recipe.Id, previousId, StringComparison.OrdinalIgnoreCase))
                       ?? Recipes.FirstOrDefault(recipe => recipe.Status == RecipeStatus.Active)
                       ?? Recipes.FirstOrDefault();
        if (restored is not null)
        {
            SelectedRecipe = restored;
            Edit.Load(restored);
        }
        else if (!Edit.IsExisting)
        {
            Edit.ResetToTemplate();
        }
    }

    [RelayCommand]
    private void New()
    {
        SelectedRecipe = null;
        Edit.ResetToTemplate();
        SetMessage(Loc.Instance["Recipe.NewHint"]);
    }

    [RelayCommand]
    private async Task SaveAsync()
    {
        if (string.IsNullOrWhiteSpace(Edit.Name))
        {
            SetMessage(Loc.Instance["Recipe.NameRequired"], MessageType.Warning);
            return;
        }

        await RunBusyAsync(async () =>
        {
            var existing = Recipes.FirstOrDefault(recipe => string.Equals(recipe.Id, Edit.Id, StringComparison.OrdinalIgnoreCase));
            var recipe = Edit.ToRecipe(existing?.Status ?? RecipeStatus.Draft);
            var result = await _service.SaveAsync(recipe);
            Report(result);
            await RefreshCoreAsync();
        });
    }

    [RelayCommand]
    private async Task ActivateRecipeAsync()
    {
        if (SelectedRecipe is null)
        {
            SetMessage(Loc.Instance["Recipe.SelectFirst"], MessageType.Warning);
            return;
        }

        await RunBusyAsync(async () =>
        {
            Report(await _service.ActivateAsync(SelectedRecipe.Id));
            await RefreshCoreAsync();
        });
    }

    [RelayCommand]
    private async Task DeleteAsync()
    {
        if (SelectedRecipe is null)
        {
            SetMessage(Loc.Instance["Recipe.SelectFirst"], MessageType.Warning);
            return;
        }

        await RunBusyAsync(async () =>
        {
            Report(await _service.DeleteAsync(SelectedRecipe.Id));
            SelectedRecipe = null;
            await RefreshCoreAsync();
        });
    }

    [RelayCommand]
    private Task ReloadAsync() => RunBusyAsync(RefreshCoreAsync);
}
