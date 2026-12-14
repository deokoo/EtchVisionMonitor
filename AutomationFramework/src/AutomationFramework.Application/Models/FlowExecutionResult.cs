namespace AutomationFramework.Application.Models;

/// <summary>流程执行结果</summary>
public sealed record FlowExecutionResult
{
    public bool IsSuccess { get; init; }
    public string Message { get; init; } = string.Empty;
    public string? FailedStep { get; init; }
    public IReadOnlyList<string> Logs { get; init; } = Array.Empty<string>();
    public DateTimeOffset StartedAt { get; init; } = DateTimeOffset.Now;
    public DateTimeOffset FinishedAt { get; init; } = DateTimeOffset.Now;

    public static FlowExecutionResult Ok(IReadOnlyList<string> logs, string message = "") =>
        new() { IsSuccess = true, Message = message, Logs = logs, FinishedAt = DateTimeOffset.Now };

    public static FlowExecutionResult Fail(string failedStep, string message, IReadOnlyList<string> logs) =>
        new() { IsSuccess = false, FailedStep = failedStep, Message = message, Logs = logs, FinishedAt = DateTimeOffset.Now };
}
