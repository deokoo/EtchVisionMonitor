using AutomationFramework.Core.Enums;

namespace AutomationFramework.Core.Services;

/// <summary>框架内部日志抽象，隔离具体日志框架</summary>
public interface IFrameworkLogger
{
    void Log(
        LogLevel level,
        string message,
        Exception? exception = null,
        IReadOnlyDictionary<string, object?>? properties = null,
        string? source = null);
}
