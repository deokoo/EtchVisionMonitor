using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Results;
using NLua;

namespace AutomationFramework.Application.Services;

/// <summary>基于 NLua 的可选流程脚本引擎</summary>
public sealed class LuaScriptEngine : IScriptEngine, IDisposable
{
    private const string ResultVariable = "__framework_result__";
    private readonly Lua _lua = new();
    private bool _disposed;

    public Task<Result> ExecuteAsync(
        string script,
        IReadOnlyDictionary<string, object?>? globals = null,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(script))
        {
            return Task.FromResult(Result.Fail("脚本内容不能为空", "SCRIPT_EMPTY"));
        }

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            ApplyGlobals(globals);
            _lua.DoString(script);
            return Task.FromResult(Result.Ok("脚本执行完成"));
        }
        catch (Exception exception)
        {
            return Task.FromResult(Result.Fail(exception.Message, "SCRIPT_EXECUTION_FAILED"));
        }
    }

    public async Task<Result<T>> EvaluateAsync<T>(
        string expression,
        IReadOnlyDictionary<string, object?>? globals = null,
        CancellationToken cancellationToken = default)
    {
        var result = await ExecuteAsync($"{ResultVariable} = {expression}", globals, cancellationToken);
        if (!result.IsSuccess)
        {
            return Result<T>.Fail(result.Message, result.ErrorCode);
        }

        var value = _lua[ResultVariable];
        if (value is T typed)
        {
            return Result<T>.Ok(typed);
        }

        if (value is null)
        {
            return Result<T>.Ok(default!);
        }

        try
        {
            var converted = (T)Convert.ChangeType(value, typeof(T));
            return Result<T>.Ok(converted);
        }
        catch (Exception exception)
        {
            return Result<T>.Fail($"脚本返回值无法转换为 {typeof(T).Name}：{exception.Message}", "SCRIPT_RESULT_TYPE_MISMATCH");
        }
    }

    private void ApplyGlobals(IReadOnlyDictionary<string, object?>? globals)
    {
        if (globals is null)
        {
            return;
        }

        foreach (var pair in globals)
        {
            _lua[pair.Key] = pair.Value;
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _lua.Dispose();
        _disposed = true;
    }
}
