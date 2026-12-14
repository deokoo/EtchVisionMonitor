using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Services;

namespace AutomationFramework.Infrastructure.Services;

/// <summary>
/// 空日志实现，用于测试或不需要日志输出的场景。
/// </summary>
public sealed class NullFrameworkLogger : IFrameworkLogger
{
    /// <summary>不执行任何操作。</summary>
    public void Log(
        LogLevel level,
        string message,
        Exception? exception = null,
        IReadOnlyDictionary<string, object?>? properties = null,
        string? source = null)
    {
    }
}
