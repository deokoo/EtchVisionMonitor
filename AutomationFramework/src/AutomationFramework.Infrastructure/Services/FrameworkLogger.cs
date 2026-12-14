using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Services;
using Serilog;
using Serilog.Events;

namespace AutomationFramework.Infrastructure.Services;

/// <summary>
/// 基于 Serilog 的框架日志实现，同时输出到控制台与 logs/log-yyyyMMdd.txt。
/// </summary>
public sealed class FrameworkLogger : IFrameworkLogger
{
    private static readonly ILogger Logger = new LoggerConfiguration()
        .MinimumLevel.Verbose()
        .WriteTo.Console(
            outputTemplate: "[{Timestamp:HH:mm:ss} {Level:u3}] {Message:lj}{NewLine}{Exception}")
        .WriteTo.File(
            Path.Combine("logs", "log-.txt"),
            rollingInterval: RollingInterval.Day,
            outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} [{Level:u3}] {Message:lj}{NewLine}{Exception}",
            retainedFileCountLimit: 30)
        .CreateLogger();

    /// <summary>写入一条框架日志。</summary>
    public void Log(
        LogLevel level,
        string message,
        Exception? exception = null,
        IReadOnlyDictionary<string, object?>? properties = null,
        string? source = null)
    {
        try
        {
            var logLevel = MapLevel(level);
            var bag = new Dictionary<string, object?>(StringComparer.Ordinal);
            if (properties is not null)
            {
                foreach (var pair in properties)
                {
                    bag[pair.Key] = pair.Value;
                }
            }

            if (!string.IsNullOrWhiteSpace(source))
            {
                bag["Source"] = source;
            }

            if (bag.Count == 0)
            {
                Logger.Write(logLevel, exception, "{Message:l}", message ?? string.Empty);
                return;
            }

            var names = new string[bag.Count];
            var values = new object?[bag.Count + 1];
            values[0] = message ?? string.Empty;
            var index = 0;
            foreach (var pair in bag)
            {
                names[index] = $"P{index}_{SanitizeName(pair.Key)}";
                values[index + 1] = pair.Value;
                index++;
            }

            var template = "{Message:l} " + string.Join(" ", names.Select(name => $"{{{name}}}"));
            Logger.Write(logLevel, exception, template, values);
        }
        catch (Exception)
        {
            // 日志系统自身不能反过来影响业务执行。
        }
    }

    private static LogEventLevel MapLevel(LogLevel level) => level switch
    {
        LogLevel.Trace => LogEventLevel.Verbose,
        LogLevel.Debug => LogEventLevel.Debug,
        LogLevel.Warning => LogEventLevel.Warning,
        LogLevel.Error => LogEventLevel.Error,
        LogLevel.Critical => LogEventLevel.Fatal,
        _ => LogEventLevel.Information
    };

    private static string SanitizeName(string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return "Value";
        }

        var chars = name.Select(character =>
            char.IsLetterOrDigit(character) || character == '_' ? character : '_').ToArray();
        return new string(chars);
    }
}
