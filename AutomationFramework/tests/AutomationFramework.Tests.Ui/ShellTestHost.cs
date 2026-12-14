using WpfApplication = System.Windows.Application;
using AutomationFramework.Core.Enums;
using System.Diagnostics;
using System.IO;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using AutomationFramework.Application.Services;
using AutomationFramework.App;
using AutomationFramework.Controls.Localization;
using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Services;
using AutomationFramework.Infrastructure.Data;
using AutomationFramework.Infrastructure.Services;
using AutomationFramework.Presentation.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace AutomationFramework.Tests.Ui;

/// <summary>
/// 无界面测试环境：在专用 STA 线程上创建 Application、加载与应用完全相同的资源字典，
/// 用 appsettings.json 中的模拟设备构造真实视图模型与主窗口（不调用 Show，不弹出任何窗口）。
/// </summary>
internal sealed class ShellTestHost : IDisposable
{
    public const int WindowWidth = 1540;
    public const int WindowHeight = 960;

    private readonly List<string> _bindingErrors = new();
    private readonly List<Exception> _unhandledExceptions = new();
    private readonly BindingErrorListener _listener = new();
    private readonly string _directory;
    private ResourceDictionary? _themeDictionary;
    private ContentPresenter? _contentPresenter;
    private readonly HashSet<DependencyObject> _loadedElements = new();

    private ShellTestHost(IServiceProvider services, AppConfiguration configuration, string directory, IDeviceModePolicy modePolicy)
    {
        Services = services;
        Configuration = configuration;
        _directory = directory;
        ModePolicy = modePolicy;
    }

    public IServiceProvider Services { get; }

    public AppConfiguration Configuration { get; }

    public IDeviceModePolicy ModePolicy { get; }

    public Window Window { get; private set; } = null!;

    /// <summary>窗口模板中承载窗口内容的 ContentPresenter（测试宿主直接对它布局）。</summary>
    public System.Windows.Controls.ContentPresenter? ContentPresenter => _contentPresenter;

    public MainViewModel Main { get; private set; } = null!;

    public IReadOnlyList<string> BindingErrors => _bindingErrors;

    public IReadOnlyList<Exception> UnhandledExceptions => _unhandledExceptions;

    public static async Task<ShellTestHost> CreateAsync()
    {
        var app = EnsureApplication();
        var directory = Path.Combine(Path.GetTempPath(), "AutomationFramework.UiTests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);

        var configuration = LoadSimulationConfiguration(directory);
        var services = new ServiceCollection()
            .AddApplicationServices(configuration)
            .BuildServiceProvider();

        Loc.Initialize(services.GetRequiredService<ILocalizationService>());
        await services.GetRequiredService<DatabaseInitializer>().InitializeAsync(CancellationToken.None);
        await DemoData.SeedRecipesAsync(services.GetRequiredService<RecipeService>(), CancellationToken.None);
        await services.GetRequiredService<DeviceManager>().InitializeAsync(CancellationToken.None);

        var host = new ShellTestHost(services, configuration, directory, services.GetRequiredService<IDeviceModePolicy>());
        host.AttachDiagnostics(app);
        await host.CreateWindowAsync(app);
        return host;
    }

    /// <summary>每个进程只创建一次 Application，并在首次调用时装载与应用相同的资源。</summary>
    private static WpfApplication EnsureApplication()
    {
        if (WpfApplication.Current is not null)
        {
            return WpfApplication.Current;
        }

        var application = new WpfApplication { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        application.Resources = AppResources.Create();
        return application;
    }

    /// <summary>读取 App 项目的 appsettings.json，仅把数据库改到临时目录。</summary>
    private static AppConfiguration LoadSimulationConfiguration(string directory)
    {
        var source = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
        if (!File.Exists(source))
        {
            throw new FileNotFoundException("未找到 appsettings.json，无法构造模拟设备。", source);
        }

        var node = JsonNode.Parse(File.ReadAllText(source)) as JsonObject ?? new JsonObject();
        node["Database"] = new JsonObject
        {
            ["ConnectionString"] = $"Data Source={Path.Combine(directory, "ui-tests.db")}",
            ["InitializeSchema"] = true
        };
        node["Language"] = "Chinese";

        var path = Path.Combine(directory, "appsettings.json");
        File.WriteAllText(path, node.ToJsonString());
        return ConfigurationLoader.Load(path);
    }

    private void AttachDiagnostics(WpfApplication app)
    {
        System.Diagnostics.PresentationTraceSources.Refresh();
        var source = System.Diagnostics.PresentationTraceSources.DataBindingSource;
        source.Switch.Level = SourceLevels.Warning;
        source.Listeners.Add(_listener);

        app.DispatcherUnhandledException += (_, args) =>
        {
            _unhandledExceptions.Add(args.Exception);
            args.Handled = true;
        };
        Dispatcher.CurrentDispatcher.UnhandledException += (_, args) =>
        {
            _unhandledExceptions.Add(args.Exception);
            args.Handled = true;
        };
    }

    private async Task CreateWindowAsync(WpfApplication app)
    {
        Main = Services.GetRequiredService<MainViewModel>();
        Window = (Window)WpfApplication.LoadComponent(new Uri(AppResources.MainWindowUri, UriKind.Relative));
        Window.DataContext = Main;
        Layout();
        await DrainAsync();
    }

    /// <summary>
    /// 不显示窗口，仅应用模板并执行一次完整布局。
    /// FluentWindow 在显示前保持 Collapsed，因此直接对窗口模板内的 ContentPresenter 做布局，
    /// 既不弹出窗口，又能让窗口内容完整实例化并完成绑定。
    /// </summary>
    public void Layout()
    {
        Window.ApplyTemplate();
        _contentPresenter ??= Descendants(Window).OfType<ContentPresenter>().FirstOrDefault();
        if (_contentPresenter is null)
        {
            throw new InvalidOperationException("未找到窗口模板中的 ContentPresenter，无法布局窗口内容。");
        }

        _contentPresenter.Measure(new Size(WindowWidth, WindowHeight));
        _contentPresenter.Arrange(new Rect(0, 0, WindowWidth, WindowHeight));
        _contentPresenter.UpdateLayout();
        RaiseLoaded(_contentPresenter);
    }

    /// <summary>
    /// 窗口显示时 WPF 会向整棵可视树广播 Loaded，部分控件在 Loaded 之后才完成初始化。
    /// 这里不显示窗口，因此对新出现的元素补发一次 Loaded。
    /// 注意：未显示的窗口中元素始终为“未加载”，Microsoft.Xaml.Behaviors 的触发器因此不会订阅事件，
    /// 导航点击在测试中通过 <see cref="AutomationFramework.Tests.Ui.ShellViewTests"/> 里的辅助方法验证。
    /// </summary>
    private void RaiseLoaded(ContentPresenter presenter)
    {
        // 不对 Window 自身补发：WPF-UI 的标题栏会在窗口 Loaded 后读取窗口句柄，未显示的窗口句柄为零。
        foreach (var element in Descendants(presenter).OfType<FrameworkElement>().ToList())
        {
            if (_loadedElements.Add(element))
            {
                try
                {
                    element.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent, element));
                }
                catch (Exception exception)
                {
                    _unhandledExceptions.Add(exception);
                }
            }
        }
    }

    /// <summary>处理 Dispatcher 队列中的全部挂起操作（含异步命令的后续部分）。</summary>
    public static async Task DrainAsync(int milliseconds = 250)
    {
        var completion = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var timer = new DispatcherTimer(
            TimeSpan.FromMilliseconds(milliseconds),
            DispatcherPriority.ApplicationIdle,
            (_, _) => completion.TrySetResult(),
            Dispatcher.CurrentDispatcher);
        timer.Start();
        await completion.Task;
        timer.Stop();
    }

    /// <summary>让页面刷新定时器走过指定秒数，验证周期刷新不抛异常。</summary>
    public static async Task WaitForTicksAsync(int ticks = 2)
    {
        for (var index = 0; index < ticks; index++)
        {
            await DrainAsync(1150);
        }
    }

    public void ApplyTheme(AppTheme theme)
    {
        AppResources.ApplyTheme(WpfApplication.Current.Resources, theme, ref _themeDictionary);
        Layout();
    }

    public Color ResolveBrushColor(string key) =>
        WpfApplication.Current.TryFindResource(key) is SolidColorBrush brush ? brush.Color : Color.FromScRgb(0, 0, 0, 0);

    public void FlushDiagnostics()
    {
        _bindingErrors.AddRange(_listener.Drain());
    }

    /// <summary>收集窗口中所有可见的文本（TextBlock、Run、按钮内容、文本框）。</summary>
    public List<string> CollectVisibleText()
    {
        var texts = new List<string>();
        Visit(Window, element =>
        {
            if (!IsEffectivelyVisible(element, _contentPresenter))
            {
                return;
            }

            switch (element)
            {
                case TextBlock block:
                    Add(texts, block.Text);
                    foreach (var run in block.Inlines.OfType<System.Windows.Documents.Run>())
                    {
                        Add(texts, run.Text);
                    }

                    break;
                case TextBox box:
                    Add(texts, box.Text);
                    break;
                case Button { Content: string content }:
                    Add(texts, content);
                    break;
                case ContentControl { Content: string text and not "" }:
                    Add(texts, text);
                    break;
            }
        });

        return texts;
    }

    public T? FindVisual<T>() where T : DependencyObject => Descendants(Window).OfType<T>().FirstOrDefault();

    public IReadOnlyList<T> FindVisuals<T>() where T : DependencyObject => Descendants(Window).OfType<T>().ToList();

    private static void Add(List<string> texts, string? text)
    {
        if (!string.IsNullOrWhiteSpace(text))
        {
            texts.Add(text.Trim());
        }
    }

    private static bool IsEffectivelyVisible(DependencyObject element, DependencyObject? stopAt)
    {
        for (var current = element; current is not null && !ReferenceEquals(current, stopAt); current = VisualTreeHelper.GetParent(current))
        {
            if (current is UIElement { Visibility: not Visibility.Visible })
            {
                return false;
            }
        }

        return true;
    }

    private static void Visit(DependencyObject root, Action<DependencyObject> action)
    {
        action(root);
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            Visit(VisualTreeHelper.GetChild(root, index), action);
        }
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        yield return root;
        for (var index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
        {
            foreach (var child in Descendants(VisualTreeHelper.GetChild(root, index)))
            {
                yield return child;
            }
        }
    }

    public void Dispose()
    {
        FlushDiagnostics();
        System.Diagnostics.PresentationTraceSources.DataBindingSource.Listeners.Remove(_listener);

        Main.Dispose();
        try
        {
            Window.DataContext = null;
        }
        catch (Exception)
        {
            // 窗口未显示，DataContext 置空失败不影响测试清理。
        }

        // DeviceManager 仅实现 IAsyncDisposable，容器必须异步释放。
        try
        {
            ((IAsyncDisposable)Services).DisposeAsync().AsTask().GetAwaiter().GetResult();
        }
        catch (Exception)
        {
            // 设备释放异常不掩盖测试结果。
        }

        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();

        try
        {
            if (Directory.Exists(_directory))
            {
                Directory.Delete(_directory, true);
            }
        }
        catch (Exception)
        {
            // 临时数据库被占用时留给系统清理。
        }
    }

    /// <summary>捕获 WPF 数据绑定错误（System.Windows.Data Error / Warning）。</summary>
    private sealed class BindingErrorListener : TraceListener
    {
        private readonly List<string> _messages = new();

        public IReadOnlyList<string> Drain()
        {
            lock (_messages)
            {
                var copy = _messages.ToList();
                _messages.Clear();
                return copy;
            }
        }

        public override void TraceEvent(TraceEventCache? cache, string source, TraceEventType eventType, int id, string? format, params object?[]? args)
        {
            if (format is null)
            {
                return;
            }

            Record(args is { Length: > 0 } ? string.Format(format, args) : format);
        }

        public override void TraceEvent(TraceEventCache? cache, string source, TraceEventType eventType, int id, string? message) => Record(message);

        public override void TraceData(TraceEventCache? cache, string source, TraceEventType eventType, int id, object? data) =>
            Record(data?.ToString());

        public override void TraceData(TraceEventCache? cache, string source, TraceEventType eventType, int id, params object?[]? data) =>
            Record(data is null ? null : string.Join(" ", data.Select(item => item?.ToString())));

        public override void Write(string? message)
        {
        }

        public override void WriteLine(string? message)
        {
        }

        private void Record(string? text)
        {
            // WPF 以“BindingExpression path error: ...”之类的文本发出绑定错误，
            // “System.Windows.Data Error: n :” 前缀由监听器自行添加，因此按两类特征匹配。
            var isBindingMessage = !string.IsNullOrEmpty(text)
                && (text.Contains("System.Windows.Data", StringComparison.Ordinal)
                    || text.Contains("BindingExpression", StringComparison.Ordinal));
            if (text is not null && isBindingMessage)
            {
                lock (_messages)
                {
                    _messages.Add(text.Trim());
                }
            }
        }
    }
}
