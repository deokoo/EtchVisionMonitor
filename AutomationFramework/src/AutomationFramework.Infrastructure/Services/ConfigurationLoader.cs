using System.Text.Json;
using System.Text.Json.Serialization;
using AutomationFramework.Core.Configuration;

namespace AutomationFramework.Infrastructure.Services;

/// <summary>
/// 从 appsettings.json 读取应用配置；无需修改项目文件即可使用。
/// </summary>
public static class ConfigurationLoader
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        Converters = { new JsonStringEnumConverter() }
    };

    /// <summary>
    /// 加载配置；文件缺失或格式错误时返回默认配置。
    /// </summary>
    /// <param name="filePath">可选配置文件路径，默认查找运行目录与当前目录的 appsettings.json。</param>
    public static AppConfiguration Load(string? filePath = null) =>
        TryLoad(filePath, out var configuration, out _) ? configuration : new AppConfiguration();

    /// <summary>
    /// 尝试加载配置并返回错误信息，便于调用方决定是否报告问题。
    /// </summary>
    public static bool TryLoad(string? filePath, out AppConfiguration configuration, out string? error)
    {
        configuration = new AppConfiguration();
        error = null;

        try
        {
            var path = ResolvePath(filePath);
            if (path is null || !File.Exists(path))
            {
                error = $"配置文件不存在：{filePath ?? "appsettings.json"}，使用默认配置。";
                return false;
            }

            var loaded = JsonSerializer.Deserialize<AppConfiguration>(File.ReadAllText(path), SerializerOptions);
            if (loaded is null)
            {
                error = "配置文件内容为空，使用默认配置。";
                return false;
            }

            configuration = loaded;
            return true;
        }
        catch (Exception exception)
        {
            error = $"读取配置文件失败：{exception.Message}";
            return false;
        }
    }

    private static string? ResolvePath(string? filePath)
    {
        if (!string.IsNullOrWhiteSpace(filePath))
        {
            return Path.IsPathRooted(filePath)
                ? filePath
                : Path.GetFullPath(Path.Combine(Directory.GetCurrentDirectory(), filePath));
        }

        var baseDirectoryPath = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
        if (File.Exists(baseDirectoryPath))
        {
            return baseDirectoryPath;
        }

        var currentDirectoryPath = Path.Combine(Directory.GetCurrentDirectory(), "appsettings.json");
        return File.Exists(currentDirectoryPath) ? currentDirectoryPath : null;
    }
}
