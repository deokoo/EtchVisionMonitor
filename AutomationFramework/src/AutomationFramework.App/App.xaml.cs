using System.Windows;
using System.Windows.Media;
using AutomationFramework.Application.Services;
using AutomationFramework.Controls.Localization;
using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Plugins;
using AutomationFramework.Core.Services;
using AutomationFramework.Infrastructure.Data;
using AutomationFramework.Infrastructure.Services;
using AutomationFramework.Presentation.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace AutomationFramework.App;

/// <summary>应用程序入口与组合根</summary>
public partial class App : System.Windows.Application
{
    private IServiceProvider? _services;
    private ResourceDictionary? _themeDictionary;
    private ApplicationTheme? _appliedUiTheme;
    private bool _industrialAccentApplied;
    private MainViewModel? _mainViewModel;

    protected override void OnStartup(StartupEventArgs e)
    {
        // 应用资源：WPF-UI 主题 → 控件库基础样式 → 应用主题画刷 → 页面样式 → 页面视图。
        Resources = AppResources.Create();
        base.OnStartup(e);
        InitializeAsync();
    }

    private async void InitializeAsync()
    {
        try
        {
            var configuration = ConfigurationLoader.Load();
            _services = new ServiceCollection()
                .AddApplicationServices(configuration)
                .BuildServiceProvider();

            // XAML 本地化入口：{l:L 键名} 取词与运行时语言切换。
            Loc.Initialize(_services.GetRequiredService<ILocalizationService>());

            var themeService = _services.GetRequiredService<IThemeService>();
            themeService.ThemeChanged += OnThemeChanged;
            ApplyTheme(themeService.CurrentTheme);

            await _services.GetRequiredService<DatabaseInitializer>().InitializeAsync(CancellationToken.None);
            await DemoData.SeedRecipesAsync(_services.GetRequiredService<RecipeService>(), CancellationToken.None);

            // 按配置创建、注册并启动全部设备（模拟模式无需任何硬件）。
            await _services.GetRequiredService<DeviceManager>().InitializeAsync(CancellationToken.None);

            var pluginHost = _services.GetRequiredService<IPluginHost>();
            await pluginHost.LoadAsync();
            await pluginHost.StartAsync();

            ShowMainWindow();
        }
        catch (Exception exception)
        {
            ShutdownApplication();
            System.Windows.MessageBox.Show(
                exception.ToString(),
                "启动失败",
                System.Windows.MessageBoxButton.OK,
                System.Windows.MessageBoxImage.Error);
            Shutdown(1);
        }
    }

    /// <summary>加载纯 XAML 主外壳，绑定主视图模型并显示。</summary>
    private void ShowMainWindow()
    {
        var mainWindow = LoadComponent(new Uri(AppResources.MainWindowUri, UriKind.Relative)) as Window
            ?? throw new InvalidOperationException("无法加载主窗口 XAML（Views/MainWindow.xaml）。");

        _mainViewModel = _services!.GetRequiredService<MainViewModel>();
        mainWindow.DataContext = _mainViewModel;
        mainWindow.Closed += OnMainWindowClosed;
        MainWindow = mainWindow;
        mainWindow.Show();
    }

    private void OnMainWindowClosed(object? sender, EventArgs e)
    {
        _mainViewModel?.Dispose();
        _mainViewModel = null;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        ShutdownApplication();
        base.OnExit(e);
    }

    /// <summary>退出清理：先停主视图模型，再停插件与设备。</summary>
    private void ShutdownApplication()
    {
        if (_services is null)
        {
            return;
        }

        try
        {
            _mainViewModel?.Dispose();
            _mainViewModel = null;
            _services.GetService<IPluginHost>()?.StopAsync().GetAwaiter().GetResult();
            _services.GetService<DeviceManager>()?.DisposeAsync().AsTask().GetAwaiter().GetResult();
            _services.GetService<EquipmentController>()?.ShutdownAsync().GetAwaiter().GetResult();
        }
        catch (Exception exception)
        {
            _services.GetService<IFrameworkLogger>()?.Log(
                LogLevel.Warning,
                "退出清理时发生异常",
                exception,
                source: nameof(App));
        }
    }

    private void OnThemeChanged(object? sender, AppTheme theme) => ApplyTheme(theme);

    /// <summary>
    /// 替换应用主题画刷字典，并同步 WPF-UI 的明暗主题与强调色。
    /// Light 与 IndustrialBlue 共用 WPF-UI 的浅色主题：二者之间切换时跳过 WPF-UI 主题重载（重载会重建全部窗口资源，是切换卡顿的主要来源），
    /// 只调整强调色。
    /// </summary>
    private void ApplyTheme(AppTheme theme)
    {
        AppResources.ApplyTheme(Resources, theme, ref _themeDictionary);

        var uiTheme = theme == AppTheme.Dark ? ApplicationTheme.Dark : ApplicationTheme.Light;
        if (_appliedUiTheme != uiTheme)
        {
            ApplicationThemeManager.Apply(uiTheme, WindowBackdropType.Mica, false);
            _appliedUiTheme = uiTheme;

            // WPF-UI 主题变化后，强调色需按当前应用主题重新套用。
            _industrialAccentApplied = false;
        }

        var useIndustrialAccent = theme == AppTheme.IndustrialBlue;
        if (useIndustrialAccent == _industrialAccentApplied)
        {
            return;
        }

        if (useIndustrialAccent)
        {
            ApplicationAccentColorManager.Apply(Colors.SteelBlue, uiTheme, true);
        }
        else
        {
            ApplicationAccentColorManager.ApplySystemAccent();
        }

        _industrialAccentApplied = useIndustrialAccent;
    }
}
