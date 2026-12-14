using System.Windows;
using Wpf.Ui.Appearance;
using Wpf.Ui.Markup;

namespace AutomationFramework.App;

/// <summary>
/// 应用资源装配：按固定顺序合并 WPF-UI 主题、控件库基础样式、应用主题画刷、页面样式与页面视图。
/// 由 <see cref="App"/> 与无界面视图测试共用，保证测试加载的资源与运行时完全一致。
/// </summary>
public static class AppResources
{
    /// <summary>主窗口的相对 pack URI：Application.LoadComponent 只接受相对 URI，运行时按 pack://application:,,,/ 解析。</summary>
    public const string MainWindowUri = "/AutomationFramework.Presentation;component/Views/MainWindow.xaml";

    private static readonly IReadOnlyDictionary<Core.Enums.AppTheme, string> ThemeUris =
        new Dictionary<Core.Enums.AppTheme, string>
        {
            [Core.Enums.AppTheme.Dark] = "pack://application:,,,/AutomationFramework.Presentation;component/Themes/Dark.xaml",
            [Core.Enums.AppTheme.Light] = "pack://application:,,,/AutomationFramework.Presentation;component/Themes/Light.xaml",
            [Core.Enums.AppTheme.IndustrialBlue] = "pack://application:,,,/AutomationFramework.Presentation;component/Themes/IndustrialBlue.xaml"
        };

    private static readonly string[] DefaultThemeOrder =
    {
        ThemeUris[Core.Enums.AppTheme.Light],
        ThemeUris[Core.Enums.AppTheme.Dark],
        ThemeUris[Core.Enums.AppTheme.IndustrialBlue]
    };

    private static readonly string[] MergedUris =
    {
        "pack://application:,,,/AutomationFramework.Controls;component/Themes/Shared.xaml",
        ThemeUris[Core.Enums.AppTheme.IndustrialBlue],
        "pack://application:,,,/AutomationFramework.Presentation;component/Themes/Styles.xaml",
        "pack://application:,,,/AutomationFramework.Presentation;component/Views/DeviceViews.xaml",
        "pack://application:,,,/AutomationFramework.Presentation;component/Views/CameraMotionViews.xaml",
        "pack://application:,,,/AutomationFramework.Presentation;component/Views/IoProcessViews.xaml",
        "pack://application:,,,/AutomationFramework.Presentation;component/Views/RecipeAlarmViews.xaml",
        "pack://application:,,,/AutomationFramework.Presentation;component/Views/TrendViews.xaml"
    };

    public static IReadOnlyCollection<string> ThemeUriOrder => DefaultThemeOrder;

    public static Uri GetThemeUri(Core.Enums.AppTheme theme) =>
        new(ThemeUris.TryGetValue(theme, out var uri) ? uri : ThemeUris[Core.Enums.AppTheme.Light], UriKind.Absolute);

    /// <summary>
    /// 创建完整的应用资源字典。主题画刷字典排在其后的页面样式/视图之前，
    /// 切换主题时由 <see cref="ApplyTheme"/> 原位替换。
    /// </summary>
    public static ResourceDictionary Create()
    {
        var dictionary = new ResourceDictionary();
        dictionary.MergedDictionaries.Add(new ThemesDictionary { Theme = ApplicationTheme.Light });
        dictionary.MergedDictionaries.Add(new ControlsDictionary());
        foreach (var uri in MergedUris)
        {
            dictionary.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri(uri, UriKind.Absolute) });
        }

        return dictionary;
    }

    /// <summary>把指定主题的画刷字典原位替换进资源集合（不改变其余合并顺序）。</summary>
    public static void ApplyTheme(ResourceDictionary resources, Core.Enums.AppTheme theme, ref ResourceDictionary? current)
    {
        var merged = resources.MergedDictionaries;
        var replacement = new ResourceDictionary { Source = GetThemeUri(theme) };

        var index = current is null
            ? merged.IndexOf(merged.FirstOrDefault(dictionary =>
                dictionary.Source is not null && DefaultThemeOrder.Contains(dictionary.Source.AbsoluteUri)))
            : merged.IndexOf(current);
        if (index >= 0)
        {
            merged[index] = replacement;
        }
        else
        {
            merged.Add(replacement);
        }

        current = replacement;
    }
}
