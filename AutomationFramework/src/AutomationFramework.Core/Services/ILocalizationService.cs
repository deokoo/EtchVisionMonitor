using AutomationFramework.Core.Enums;

namespace AutomationFramework.Core.Services;

/// <summary>运行时中英文切换服务</summary>
public interface ILocalizationService
{
    AppLanguage CurrentLanguage { get; }
    IReadOnlyCollection<AppLanguage> SupportedLanguages { get; }

    string GetString(string key, params object?[] arguments);

    /// <summary>判断词条是否已定义（当前语言或英文回退任一存在即视为存在）。</summary>
    bool Contains(string key);
    void ChangeLanguage(AppLanguage language);
    void Reload();

    event EventHandler<AppLanguage>? LanguageChanged;
}
