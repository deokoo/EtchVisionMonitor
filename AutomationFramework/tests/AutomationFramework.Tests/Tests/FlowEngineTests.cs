using AutomationFramework.Application.Services;
using AutomationFramework.Core.Models;
using AutomationFramework.Core.Results;
using AutomationFramework.Infrastructure.Services;
using Xunit;

namespace AutomationFramework.Tests.Tests;

public class FlowEngineTests
{
    [Fact]
    public async Task ExecuteAsync_ShouldRunRegisteredHandler()
    {
        using var scriptEngine = new LuaScriptEngine();
        var engine = new FlowEngine(scriptEngine, new NullFrameworkLogger());
        var executed = false;

        engine.RegisterHandler("noop", (_, _, _) =>
        {
            executed = true;
            return Task.FromResult(Result.Ok());
        });

        var recipe = new Recipe
        {
            Id = "recipe.test",
            Name = "测试配方",
            Steps = new[]
            {
                new RecipeStep { Order = 1, Name = "空步骤", Action = "noop" }
            }
        };

        var result = await engine.ExecuteAsync(recipe);

        Assert.True(result.IsSuccess);
        Assert.True(executed);
        Assert.Single(result.Logs);
    }
}
