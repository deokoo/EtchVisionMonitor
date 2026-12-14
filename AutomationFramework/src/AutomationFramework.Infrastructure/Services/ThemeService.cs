using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Services;

namespace AutomationFramework.Infrastructure.Services;

/// <summary>
/// 管理 Dark/Light/IndustrialBlue 三种主题的运行时切换。
/// </summary>
public sealed class ThemeService : IThemeService
{
    private static readonly AppTheme[] Themes =
    {
        AppTheme.Dark,
        AppTheme.Light,
        AppTheme.IndustrialBlue
    };

    private readonly object _gate = new();
    private AppTheme _currentTheme;

    /// <summary>初始化主题服务。</summary>
    /// <param name="configuration">应用配置，用于设置初始主题。</param>
    public ThemeService(AppConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        _currentTheme = configuration.Theme;
    }

    /// <summary>主题切换事件。</summary>
    public event EventHandler<AppTheme>? ThemeChanged;

    /// <summary>当前主题。</summary>
    public AppTheme CurrentTheme
    {
        get
        {
            lock (_gate)
            {
                return _currentTheme;
            }
        }
    }

    /// <summary>支持的主题集合。</summary>
    public IReadOnlyCollection<AppTheme> SupportedThemes => Themes;

    /// <summary>切换主题；同一主题不会重复触发事件。</summary>
    public void ChangeTheme(AppTheme theme)
    {
        lock (_gate)
        {
            if (_currentTheme == theme)
            {
                return;
            }

            _currentTheme = theme;
        }

        ThemeChanged?.Invoke(this, theme);
    }
}
