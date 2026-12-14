using AutomationFramework.Core.Results;

namespace AutomationFramework.Application.Services;

/// <summary>流程脚本执行抽象</summary>
public interface IScriptEngine
{
    Task<Result> ExecuteAsync(
        string script,
        IReadOnlyDictionary<string, object?>? globals = null,
        CancellationToken cancellationToken = default);

    Task<Result<T>> EvaluateAsync<T>(
        string expression,
        IReadOnlyDictionary<string, object?>? globals = null,
        CancellationToken cancellationToken = default);
}
