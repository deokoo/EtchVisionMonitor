using AutomationFramework.Core.Enums;

namespace AutomationFramework.Core.Services;

/// <summary>运行时主题切换服务</summary>
public interface IThemeService
{
    AppTheme CurrentTheme { get; }
    IReadOnlyCollection<AppTheme> SupportedThemes { get; }

    void ChangeTheme(AppTheme theme);

    event EventHandler<AppTheme>? ThemeChanged;
}
