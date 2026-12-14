using AutomationFramework.Application.Services;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;

namespace AutomationFramework.App;

/// <summary>演示数据：首次启动且配方库为空时写入示例配方，保证配方页有内容可操作。</summary>
public static class DemoData
{
    public static Recipe CreateDemoRecipe(string id, string name, string version) => new()
    {
        Id = id,
        Name = name,
        Version = version,
        Status = RecipeStatus.Draft,
        Parameters = new List<RecipeParameter>
        {
            new() { Name = "ChamberPressure", Value = "1.2", Unit = "Pa" },
            new() { Name = "RfPower", Value = "300", Unit = "W" },
            new() { Name = "GasFlow", Value = "100", Unit = "sccm" }
        },
        Steps = new List<RecipeStep>
        {
            new() { Order = 1, Name = "装载", Action = "Load" },
            new() { Order = 2, Name = "抽真空", Action = "PumpDown" },
            new() { Order = 3, Name = "工艺处理", Action = "RfProcess" },
            new() { Order = 4, Name = "破真空", Action = "Vent" },
            new() { Order = 5, Name = "卸载", Action = "Unload" }
        }
    };

    public static async Task SeedRecipesAsync(RecipeService recipes, CancellationToken cancellationToken = default)
    {
        var existing = await recipes.GetAllAsync(cancellationToken);
        if (!existing.IsSuccess || existing.Value is null || existing.Value.Count > 0)
        {
            return;
        }

        await recipes.SaveAsync(CreateDemoRecipe("DEMO-ETCH", "刻蚀工艺", "1.2"), cancellationToken);
        await recipes.SaveAsync(CreateDemoRecipe("DEMO-DEP", "沉积工艺", "0.8"), cancellationToken);
    }
}
