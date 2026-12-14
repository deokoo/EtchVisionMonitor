namespace AutomationFramework.Core.Results;

/// <summary>通用操作结果，避免用异常做业务分支</summary>
public class Result
{
    public bool IsSuccess { get; init; }
    public string Message { get; init; } = string.Empty;
    public string ErrorCode { get; init; } = string.Empty;
    public DateTime Timestamp { get; init; } = DateTime.Now;

    public static Result Ok(string message = "") => new() { IsSuccess = true, Message = message };

    public static Result Fail(string message, string errorCode = "") =>
        new() { IsSuccess = false, Message = message, ErrorCode = errorCode };
}

/// <summary>泛型操作结果</summary>
public class Result<T> : Result
{
    public T? Value { get; init; }

    public static Result<T> Ok(T value, string message = "") =>
        new() { IsSuccess = true, Message = message, Value = value };

    public new static Result<T> Fail(string message, string errorCode = "") =>
        new() { IsSuccess = false, Message = message, ErrorCode = errorCode };
}
