using AutomationFramework.Application.Models;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;
using AutomationFramework.Core.Results;
using AutomationFramework.Core.Services;

namespace AutomationFramework.Application.Services;

/// <summary>配方步骤处理器</summary>
public delegate Task<Result> FlowStepHandler(
    RecipeStep step,
    IReadOnlyDictionary<string, object?> context,
    CancellationToken cancellationToken);

/// <summary>配方流程引擎：支持注册处理器、Lua 脚本与条件表达式</summary>
public sealed class FlowEngine
{
    private readonly IScriptEngine _scriptEngine;
    private readonly IFrameworkLogger _logger;
    private readonly Dictionary<string, FlowStepHandler> _handlers = new(StringComparer.OrdinalIgnoreCase);

    public FlowEngine(IScriptEngine scriptEngine, IFrameworkLogger logger)
    {
        _scriptEngine = scriptEngine;
        _logger = logger;
    }

    public void RegisterHandler(string action, FlowStepHandler handler)
    {
        if (string.IsNullOrWhiteSpace(action))
        {
            throw new ArgumentException("动作名称不能为空", nameof(action));
        }

        _handlers[action] = handler;
    }

    public async Task<FlowExecutionResult> ExecuteAsync(Recipe recipe, CancellationToken cancellationToken = default)
    {
        var startedAt = DateTimeOffset.Now;
        var logs = new List<string>();

        if (recipe is null)
        {
            return FlowExecutionResult.Fail("-", "配方不能为空", logs) with { StartedAt = startedAt };
        }

        foreach (var step in recipe.Steps.OrderBy(item => item.Order))
        {
            cancellationToken.ThrowIfCancellationRequested();
            logs.Add($"[{DateTimeOffset.Now:HH:mm:ss}] 步骤 {step.Order}: {step.Name}");

            var context = new Dictionary<string, object?>
            {
                ["recipe"] = recipe,
                ["step"] = step,
                ["parameters"] = step.Parameters
            };

            var result = await ExecuteStepAsync(step, context, cancellationToken);
            if (!result.IsSuccess)
            {
                _logger.Log(LogLevel.Error, $"步骤 {step.Order} 执行失败：{result.Message}", source: nameof(FlowEngine));
                return FlowExecutionResult.Fail(step.Name, result.Message, logs) with { StartedAt = startedAt };
            }
        }

        return FlowExecutionResult.Ok(logs, "流程执行完成") with { StartedAt = startedAt };
    }

    private async Task<Result> ExecuteStepAsync(
        RecipeStep step,
        IReadOnlyDictionary<string, object?> context,
        CancellationToken cancellationToken)
    {
        var action = step.Action ?? string.Empty;

        if (action.StartsWith("lua:", StringComparison.OrdinalIgnoreCase))
        {
            return await _scriptEngine.ExecuteAsync(action[4..], context, cancellationToken);
        }

        if (action.StartsWith("if:", StringComparison.OrdinalIgnoreCase))
        {
            var condition = await _scriptEngine.EvaluateAsync<bool>(action[3..], context, cancellationToken);
            return condition.IsSuccess && condition.Value
                ? Result.Ok("条件满足")
                : Result.Fail(condition.Message, "FLOW_CONDITION_NOT_MET");
        }

        if (_handlers.TryGetValue(action, out var handler))
        {
            return await handler(step, context, cancellationToken);
        }

        return string.IsNullOrWhiteSpace(action)
            ? Result.Ok("空步骤已跳过")
            : Result.Fail($"未注册的动作：{action}", "FLOW_ACTION_NOT_REGISTERED");
    }
}
