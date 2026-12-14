using System.Reflection;
using System.Text.RegularExpressions;
using System.Windows;
using AutomationFramework.Application.Services;
using AutomationFramework.Controls.Controls;
using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Services;
using AutomationFramework.Presentation.ViewModels;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Xaml.Behaviors;
using Xunit;
using FluentWindow = Wpf.Ui.Controls.FluentWindow;
using NavigationView = Wpf.Ui.Controls.NavigationView;
using NavigationViewItem = Wpf.Ui.Controls.NavigationViewItem;
using TitleBar = Wpf.Ui.Controls.TitleBar;
using EventTrigger = Microsoft.Xaml.Behaviors.EventTrigger;
using TriggerAction = Microsoft.Xaml.Behaviors.TriggerAction;

namespace AutomationFramework.Tests.Ui;

/// <summary>
/// 主外壳与页面视图的无界面验证：加载与应用相同的 XAML 资源，在模拟设备上导航全部 12 个页面，
/// 断言标题栏按钮、导航、页面内容、运行时语言/主题/模式切换，以及没有绑定错误与未处理异常。
/// </summary>
public sealed partial class ShellViewTests
{
    private static readonly string[] PageKeys =
    {
        "dashboard", "devices", "camera", "motion", "io", "process", "recipe", "alarm", "trend", "secs", "e84", "settings"
    };

    private static readonly string[] ChineseTitles =
    {
        "运行总览", "设备监控", "相机", "运动控制", "I/O 监控", "工艺参数", "配方管理", "报警中心", "数据趋势", "SECS/GEM", "E84 装载口", "系统设置"
    };

    private static readonly string[] EnglishTitles =
    {
        "Overview", "Device Monitor", "Camera", "Motion Control", "I/O Monitor", "Process Parameters", "Recipe Management", "Alarm Center", "Trend", "SECS/GEM", "E84 Load Port", "Settings"
    };

    private static readonly string[] ChineseNavigation =
    {
        "总览", "设备监控", "相机", "运动控制", "I/O 监控", "工艺参数", "配方管理", "报警中心", "数据趋势", "SECS/GEM", "E84 装载口", "系统设置"
    };

    private static readonly string[] EnglishNavigation =
    {
        "Overview", "Devices", "Camera", "Motion", "I/O Monitor", "Process", "Recipes", "Alarms", "Trend", "SECS/GEM", "E84 Load Port", "Settings"
    };

    private static readonly Type[] ViewModelTypes =
    {
        typeof(DashboardViewModel), typeof(DeviceMonitorViewModel), typeof(CameraViewModel), typeof(MotionViewModel),
        typeof(IoViewModel), typeof(ProcessViewModel), typeof(RecipeViewModel), typeof(AlarmViewModel),
        typeof(TrendViewModel), typeof(SecsGemViewModel), typeof(E84ViewModel), typeof(SettingsViewModel)
    };

    // 词条键的每一段都以大写字母开头（如 Device.Details）；设备 Id（plc.sim）等小写标识符不算。
    [GeneratedRegex("^[A-Z][A-Za-z0-9]*(\\.[A-Z][A-Za-z0-9]*)+$")]
    private static partial Regex RawKeyPattern();

    [Fact]
    public void Shell_HasFluentTitleBarAndNavigation()
    {
        StaRunner.Run(async () =>
        {
            using var host = await ShellTestHost.CreateAsync();

            var window = Assert.IsType<FluentWindow>(host.Window);
            Assert.True(window.ExtendsContentIntoTitleBar);

            var titleBar = host.FindVisual<TitleBar>();
            Assert.NotNull(titleBar);
            Assert.True(titleBar.ShowMinimize);
            Assert.True(titleBar.ShowMaximize);
            Assert.True(titleBar.ShowClose);
            Assert.Equal("通用自动化设备上位机框架", titleBar.Title);

            Assert.Single(host.FindVisuals<ThemeSwitcher>());
            Assert.Single(host.FindVisuals<LanguageSwitcher>());
            Assert.Single(host.FindVisuals<SimRealToggle>());
            Assert.Single(host.FindVisuals<StatusBarPanel>());
            Assert.Single(host.FindVisuals<AlarmBanner>());

            var items = NavigationItems(host);
            Assert.Equal(12, items.Count);
            Assert.Equal(ChineseNavigation, items.Select(item => item.Content as string).ToArray());
            Assert.Equal("导航", host.FindVisual<NavigationView>()?.PaneTitle);

            AssertClean(host);
        });
    }

    [Fact]
    public void Navigation_ShouldClickThroughAllPagesWithContent()
    {
        StaRunner.Run(async () =>
        {
            using var host = await ShellTestHost.CreateAsync();
            var items = NavigationItems(host);

            for (var index = 0; index < PageKeys.Length; index++)
            {
                var item = items[index];
                var key = PageKeys[index];

                // 与真实点击一致：导航项上的 Click 触发器执行 NavigateCommand。
                await ClickNavigationItemAsync(host, item);
                await ShellTestHost.DrainAsync();
                host.Layout();

                Assert.Equal(key, host.Main.CurrentKey);
                Assert.IsType(ViewModelTypes[index], host.Main.CurrentViewModel);
                Assert.True(item.IsActive, $"导航项 {key} 应处于激活状态");

                var header = host.FindVisual<PageHeader>();
                Assert.NotNull(header);
                Assert.Equal(ChineseTitles[index], header.Title);
                Assert.False(string.IsNullOrWhiteSpace(header.Subtitle), $"{key} 缺少副标题");

                var texts = host.CollectVisibleText();
                AssertNoRawKeys(texts, key);
                var distinct = texts.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                Assert.True(distinct.Count >= 10, $"页面 {key} 渲染的文本过少（{distinct.Count}）：{string.Join(" | ", distinct)}");

                VerifyPageContent(host, key);
            }

            AssertClean(host);
        });
    }

    [Fact]
    public void Pages_ShouldRunCommandsAndSurvivePeriodicRefresh()
    {
        StaRunner.Run(async () =>
        {
            using var host = await ShellTestHost.CreateAsync();
            var registry = Service<IDeviceRegistry>(host);

            // 相机：进入页面自动取流并显示帧。
            await NavigateAsync(host, "camera");
            var camera = Page<CameraViewModel>(host);
            Assert.True(camera.HasCamera);
            await ShellTestHost.WaitForTicksAsync(2);
            Assert.NotNull(camera.Frame);
            var viewport = host.FindVisual<CameraViewport>();
            Assert.NotNull(viewport);
            Assert.True(viewport.HasFrame);

            // 运动：3 个轴、位置面板与定位命令。
            await NavigateAsync(host, "motion");
            var motion = Page<MotionViewModel>(host);
            Assert.Equal(3, motion.Axes.Count);
            Assert.NotNull(motion.SelectedAxis);
            await motion.HomeCommand.ExecuteAsync(null);
            await ShellTestHost.DrainAsync();
            await motion.MoveAbsoluteCommand.ExecuteAsync(null);
            await ShellTestHost.DrainAsync();
            await ShellTestHost.WaitForTicksAsync(1);

            // I/O：点位实时值，数字输出可切换。
            await NavigateAsync(host, "io");
            var io = Page<IoViewModel>(host);
            Assert.NotEmpty(io.Values);
            var output = io.Values.First(point => point.IsWritable);
            var before = output.IsOn;
            await output.ToggleCommand.ExecuteAsync(!before);
            await ShellTestHost.DrainAsync();
            await ShellTestHost.WaitForTicksAsync(1);
            Assert.Equal(!before, output.IsOn);

            // 工艺：参数可下发。
            await NavigateAsync(host, "process");
            var process = Page<ProcessViewModel>(host);
            Assert.NotEmpty(process.Parameters);
            var parameter = process.Parameters[0];
            var target = parameter.PendingTarget;
            await parameter.ApplyCommand.ExecuteAsync(null);
            await ShellTestHost.DrainAsync();
            Assert.Equal(target, parameter.Target);
            Assert.NotEmpty(host.FindVisuals<ProcessGauge>());
            Assert.NotEmpty(host.FindVisuals<NumericValueBox>());

            // 配方：示例配方、编辑与激活。
            await NavigateAsync(host, "recipe");
            var recipe = Page<RecipeViewModel>(host);
            Assert.Equal(2, recipe.Recipes.Count);
            Assert.NotNull(recipe.SelectedRecipe);
            Assert.Equal(recipe.SelectedRecipe!.Name, recipe.Edit.Name);
            Assert.Single(host.FindVisuals<RecipeEditor>());
            await recipe.ActivateRecipeCommand.ExecuteAsync(null);
            await ShellTestHost.DrainAsync();
            Assert.Equal(recipe.SelectedRecipe?.Name, recipe.ActiveRecipeName);
            var active = await Service<RecipeService>(host).GetActiveAsync();
            Assert.True(active.IsSuccess);
            Assert.Equal(recipe.ActiveRecipeName, active.Value?.Name);

            // 报警：触发演示报警 → 横幅与列表出现 → 全部确认。
            await NavigateAsync(host, "alarm");
            var alarm = Page<AlarmViewModel>(host);
            await alarm.RaiseDemoCommand.ExecuteAsync("Critical");
            await ShellTestHost.DrainAsync();
            Assert.Single(alarm.Alarms);
            Assert.Equal("1", alarm.CriticalCountText);
            await ShellTestHost.WaitForTicksAsync(1);
            Assert.Single(host.Main.ActiveAlarms);
            Assert.NotNull(host.Main.PrimaryAlarm);
            Assert.Contains(host.CollectVisibleText(), text => text.Contains("活动报警 1 条"));
            await alarm.AcknowledgeAllCommand.ExecuteAsync(null);
            await ShellTestHost.DrainAsync();
            Assert.True(alarm.Alarms.All(item => item.IsAcknowledged));

            // 趋势：采样后出现曲线数据。
            await NavigateAsync(host, "trend");
            var trend = Page<TrendViewModel>(host);
            Assert.NotEmpty(trend.Tags);
            await ShellTestHost.WaitForTicksAsync(2);
            Assert.True(trend.HasData);
            Assert.NotEmpty(trend.Values);
            Assert.Single(host.FindVisuals<ChartHost>());
            Assert.Contains(host.CollectVisibleText(), text => text.Contains("当前"));

            // SECS/GEM：发送 S1F1 必须收到 S1F2 应答。
            await NavigateAsync(host, "secs");
            var secs = Page<SecsGemViewModel>(host);
            Assert.True(secs.HasHost);
            Assert.True(secs.IsLinked);
            await secs.SendS1F1Command.ExecuteAsync(null);
            await ShellTestHost.DrainAsync();
            Assert.True(secs.Log.Count >= 2, "报文日志应包含发送与应答两条记录");
            Assert.True(secs.Log[0].IsReceived, "最新一条应为接收到的应答");
            Assert.Equal("1F2", secs.Log[0].StreamFunction);
            Assert.Equal("1F1", secs.Log[1].StreamFunction);
            await secs.SendTerminalCommand.ExecuteAsync(null);
            await ShellTestHost.DrainAsync();
            Assert.Contains(secs.Log, entry => entry.StreamFunction == "10F1");

            // E84：10 个信号，搬运请求写入记录，输出信号可切换。
            await NavigateAsync(host, "e84");
            var e84 = Page<E84ViewModel>(host);
            Assert.True(e84.HasInterface);
            Assert.Equal(10, e84.Signals.Count);
            await e84.RequestLoadCommand.ExecuteAsync(null);
            await ShellTestHost.DrainAsync();
            Assert.NotEmpty(e84.History);
            await e84.ToggleSignalCommand.ExecuteAsync(e84.Signals.First(signal => signal.IsOutput));
            await ShellTestHost.DrainAsync();

            // 设备监控：单设备断开/连接/启动/停止。
            await NavigateAsync(host, "devices");
            var devices = Page<DeviceMonitorViewModel>(host);
            Assert.Equal(7, devices.Devices.Count);
            var plc = devices.Devices.First(device => device.Id == "plc.sim");
            await plc.DisconnectCommand.ExecuteAsync(null);
            await ShellTestHost.DrainAsync();
            await plc.ConnectCommand.ExecuteAsync(null);
            await ShellTestHost.DrainAsync();
            await plc.StartCommand.ExecuteAsync(null);
            await ShellTestHost.DrainAsync();
            await plc.StopCommand.ExecuteAsync(null);
            await ShellTestHost.DrainAsync();

            // 总览：全部连接/启动，周期刷新后设备数量不变。
            await NavigateAsync(host, "dashboard");
            var dashboard = Page<DashboardViewModel>(host);
            Assert.Equal(7, dashboard.Devices.Count);
            await dashboard.ConnectAllCommand.ExecuteAsync(null);
            await ShellTestHost.DrainAsync();
            await dashboard.StartAllCommand.ExecuteAsync(null);
            await ShellTestHost.DrainAsync();
            await ShellTestHost.WaitForTicksAsync(2);
            Assert.Equal(7, registry.Devices.Count);

            AssertClean(host);
        });
    }

    [Fact]
    public void LanguageSwitch_ShouldRebuildAllTextsAtRuntime()
    {
        StaRunner.Run(async () =>
        {
            using var host = await ShellTestHost.CreateAsync();
            var localization = Service<ILocalizationService>(host);
            Assert.Equal(AppLanguage.Chinese, localization.CurrentLanguage);

            host.Main.ChangeLanguageCommand.Execute(AppLanguage.English);
            await ShellTestHost.DrainAsync();
            host.Layout();

            Assert.Equal(AppLanguage.English, localization.CurrentLanguage);
            Assert.Equal("Overview", host.Main.PageTitle);
            Assert.Equal("Navigation", host.FindVisual<NavigationView>()?.PaneTitle);
            Assert.Equal(EnglishNavigation, NavigationItems(host).Select(item => item.Content as string).ToArray());

            var shellTexts = host.CollectVisibleText();
            AssertNoRawKeys(shellTexts, "english:shell");
            AssertShows(shellTexts, "Devices");
            AssertShows(shellTexts, "Connected");
            AssertShows(shellTexts, "Simulation");
            AssertShows(shellTexts, "Ready");
            AssertShows(shellTexts, "Industrial blue");
            AssertShows(shellTexts, "English");
            Assert.DoesNotContain(shellTexts, text => text == "运行总览");

            for (var index = 0; index < PageKeys.Length; index++)
            {
                await NavigateAsync(host, PageKeys[index]);
                var header = host.FindVisual<PageHeader>();
                Assert.NotNull(header);
                Assert.Equal(EnglishTitles[index], header.Title);
                var pageTexts = host.CollectVisibleText();
                AssertNoRawKeys(pageTexts, "english:" + PageKeys[index]);
                // 中英文写法相同的标题/导航文字（如 SECS/GEM）不算残留；导航栏在每一页都可见，因此与全部英文条目比较。
                var leftover = pageTexts
                    .Where(text => ChineseTitles.Contains(text) || ChineseNavigation.Contains(text))
                    .Where(text => !EnglishTitles.Contains(text) && !EnglishNavigation.Contains(text))
                    .Distinct().ToList();
                Assert.True(leftover.Count == 0, $"英文模式下页面 {PageKeys[index]} 仍有中文标题/导航文字：{string.Join(" | ", leftover)}；实际文本：{string.Join(" | ", pageTexts.Distinct())}");
            }

            host.Main.ChangeLanguageCommand.Execute(AppLanguage.Chinese);
            await ShellTestHost.DrainAsync();
            host.Layout();
            Assert.Equal(AppLanguage.Chinese, localization.CurrentLanguage);
            Assert.Equal("系统设置", host.Main.PageTitle);
            Assert.Equal("导航", host.FindVisual<NavigationView>()?.PaneTitle);
            Assert.Equal(ChineseNavigation, NavigationItems(host).Select(item => item.Content as string).ToArray());
            Assert.Contains(host.CollectVisibleText(), text => text == "已连接");

            AssertClean(host);
        });
    }

    [Fact]
    public void DeviceMonitor_ShouldShowSelectedDeviceDetailsWithLiveValues()
    {
        StaRunner.Run(async () =>
        {
            using var host = await ShellTestHost.CreateAsync();
            await NavigateAsync(host, "devices");
            var page = Page<DeviceMonitorViewModel>(host);
            var plc = page.Devices.First(device => device.Id == "plc.sim");
            page.SelectedDevice = plc;
            await ShellTestHost.WaitForTicksAsync(2);
            host.Layout();

            // 选中设备后显示详情面板（而不是空状态提示），扩展信息以本地化标签 + 数值列出。
            var texts = host.CollectVisibleText();
            AssertShows(texts, "扩展信息");
            AssertShows(texts, "协议");
            Assert.Contains(texts, text => text == "D101");
            Assert.DoesNotContain(texts, text => text.Contains("在左侧选择一台设备"));
            AssertNoRawKeys(texts, "devices:details");

            // 已启动的模拟设备在明细中给出实时数值，并随周期刷新变化。
            Assert.Equal("ON", plc.Details.First(item => item.Key == "M0").Value);
            var heartbeat = plc.Details.First(item => item.Key == "D100").Value;
            Assert.Contains(texts, text => text == heartbeat);
            await ShellTestHost.WaitForTicksAsync(1);
            Assert.NotEqual(heartbeat, plc.Details.First(item => item.Key == "D100").Value);

            // 工艺子系统：回读项显示为“参数标签 + 回读”，而不是原始键名。
            page.SelectedDevice = page.Devices.First(device => device.Id == "process.sim");
            await ShellTestHost.DrainAsync();
            host.Layout();
            AssertShows(host.CollectVisibleText(), "设定值 回读");

            AssertClean(host);
        });
    }

    [Fact]
    public void ThemeSwitch_ShouldSwapApplicationBrushes()
    {
        StaRunner.Run(async () =>
        {
            using var host = await ShellTestHost.CreateAsync();

            var industrial = host.ResolveBrushColor("AppBackgroundBrush");
            host.ApplyTheme(AppTheme.Dark);
            var dark = host.ResolveBrushColor("AppBackgroundBrush");
            host.ApplyTheme(AppTheme.Light);
            var light = host.ResolveBrushColor("AppBackgroundBrush");

            Assert.NotEqual(industrial, dark);
            Assert.NotEqual(industrial, light);
            Assert.NotEqual(dark, light);
            Assert.NotEqual(ColorFromHex("#00000000"), dark);

            // 页面样式通过 DynamicResource 引用画刷，切换后必须解析到新颜色。
            foreach (var key in new[] { "AppSurfaceBrush", "AppForegroundBrush", "AppAccentBrush", "AppBorderBrush" })
            {
                Assert.True(host.ResolveBrushColor(key).A > 0, $"主题画刷 {key} 未定义");
            }

            host.ApplyTheme(AppTheme.IndustrialBlue);
            Assert.Equal(industrial, host.ResolveBrushColor("AppBackgroundBrush"));

            AssertClean(host);
        });
    }

    [Fact]
    public void ModeSwitch_ShouldRebuildDevicesAndReloadPages()
    {
        StaRunner.Run(async () =>
        {
            using var host = await ShellTestHost.CreateAsync();
            var registry = Service<IDeviceRegistry>(host);
            var manager = Service<DeviceManager>(host);
            var policy = Service<IDeviceModePolicy>(host);

            await NavigateAsync(host, "devices");
            Assert.All(registry.Devices, device => Assert.Equal(DeviceMode.Simulation, device.Mode));

            // 全局切换到真实模式：缺少硬件的设备逐台回退，但设备不能丢失，页面必须重新加载。
            await host.Main.ChangeGlobalModeCommand.ExecuteAsync(DeviceMode.Real);
            await WaitUntilAsync(() => !manager.IsSwitching && !host.Main.IsSwitchingMode);
            host.Layout();

            Assert.Equal(7, registry.Devices.Count);
            Assert.Equal(DeviceMode.Real, policy.GlobalMode);
            Assert.Equal(DeviceMode.Real, host.Main.GlobalMode);
            Assert.True(host.Main.CurrentViewModel is DeviceMonitorViewModel);
            Assert.Equal(7, Page<DeviceMonitorViewModel>(host).Devices.Count);
            Assert.False(string.IsNullOrWhiteSpace(host.Main.StatusText));

            await NavigateAsync(host, "camera");
            Assert.True(Page<CameraViewModel>(host).HasCamera);

            // 切回模拟模式：全部设备回到模拟。
            await host.Main.ChangeGlobalModeCommand.ExecuteAsync(DeviceMode.Simulation);
            await WaitUntilAsync(() => !manager.IsSwitching && !host.Main.IsSwitchingMode);
            Assert.Equal(7, registry.Devices.Count);
            Assert.All(registry.Devices, device => Assert.Equal(DeviceMode.Simulation, device.Mode));
            Assert.Equal(DeviceMode.Simulation, policy.GlobalMode);

            // 单设备模式覆盖：相机没有真实后端，尝试切 Real 应明确回退且不留下虚假的 Real 覆盖。
            await NavigateAsync(host, "settings");
            var camera = Page<SettingsViewModel>(host).Devices.First(device => device.Id == "camera.sim");
            await camera.ToggleModeCommand.ExecuteAsync(DeviceMode.Real);
            await WaitUntilAsync(() => !manager.IsSwitching);
            Assert.False(policy.Overrides.ContainsKey("camera.sim"));
            Assert.Equal(DeviceMode.Simulation, registry.Devices.Single(device => device.Id == "camera.sim").Mode);
            Assert.Contains("未配置真实后端", host.Main.StatusText);
            Assert.Equal(7, registry.Devices.Count);

            // PLC 有真实驱动（离线只记警告），单设备覆盖与清除应生效。
            await NavigateAsync(host, "settings");
            var plc = Page<SettingsViewModel>(host).Devices.First(device => device.Id == "plc.sim");
            await plc.ToggleModeCommand.ExecuteAsync(DeviceMode.Real);
            await WaitUntilAsync(() => !manager.IsSwitching);
            Assert.True(policy.Overrides.ContainsKey("plc.sim"));
            Assert.Equal(DeviceMode.Real, registry.Devices.Single(device => device.Id == "plc.sim").Mode);
            Assert.Equal(7, registry.Devices.Count);

            await NavigateAsync(host, "settings");
            var again = Page<SettingsViewModel>(host).Devices.First(device => device.Id == "plc.sim");
            Assert.True(again.HasOverride);
            await again.ClearOverrideCommand.ExecuteAsync(null);
            await WaitUntilAsync(() => !manager.IsSwitching);
            Assert.False(policy.Overrides.ContainsKey("plc.sim"));
            Assert.Equal(DeviceMode.Simulation, policy.ResolveMode("plc.sim"));
            Assert.Equal(7, registry.Devices.Count);

            AssertClean(host);
        });
    }

    private static T Page<T>(ShellTestHost host) => Assert.IsType<T>(host.Main.CurrentViewModel);

    private static T Service<T>(ShellTestHost host) where T : notnull => host.Services.GetRequiredService<T>();

    private static System.Windows.Media.Color ColorFromHex(string hex) =>
        (System.Windows.Media.Color)System.Windows.Media.ColorConverter.ConvertFromString(hex);

    private static List<NavigationViewItem> NavigationItems(ShellTestHost host)
    {
        var navigation = host.FindVisual<NavigationView>();
        Assert.NotNull(navigation);
        return navigation.MenuItems.OfType<NavigationViewItem>()
            .Concat(navigation.FooterMenuItems.OfType<NavigationViewItem>())
            .ToList();
    }

    private static async Task NavigateAsync(ShellTestHost host, string key)
    {
        var index = Array.IndexOf(PageKeys, key);
        await ClickNavigationItemAsync(host, NavigationItems(host)[index]);
        await ShellTestHost.DrainAsync();
        host.Layout();
        if (!string.Equals(key, host.Main.CurrentKey, StringComparison.Ordinal))
        {
            host.FlushDiagnostics();
            Assert.Fail($"点击导航项“{key}”后当前页面为“{host.Main.CurrentKey}”。绑定错误：{string.Join(" || ", host.BindingErrors.Distinct())}");
        }
    }

    /// <summary>
    /// 模拟点击导航项：校验 XAML 中声明的触发器接线（Click → 已解析的 NavigateCommand → 页面键），
    /// 然后执行该触发器的动作。未显示的窗口里元素始终未 Loaded，Microsoft.Xaml.Behaviors 不会真正订阅 Click，
    /// 因此这里直接调用动作；动作执行的内容与窗口显示后真实点击时完全相同。
    /// </summary>
    private static Task ClickNavigationItemAsync(ShellTestHost host, NavigationViewItem item)
    {
        var trigger = Assert.Single(Interaction.GetTriggers(item).OfType<EventTrigger>());
        Assert.Equal("Click", trigger.EventName);
        var action = Assert.Single(trigger.Actions.OfType<InvokeCommandAction>());
        var command = action.Command;
        Assert.NotNull(command);
        Assert.Same(host.Main.NavigateCommand, command);
        Assert.True(command!.CanExecute(action.CommandParameter), $"NavigateCommand 不能执行参数“{action.CommandParameter}”。");

        typeof(TriggerAction).GetMethod("CallInvoke", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(action, new object?[] { EventArgs.Empty });
        return Task.CompletedTask;
    }

    private static async Task WaitUntilAsync(Func<bool> condition)
    {
        var deadline = DateTime.UtcNow.AddMinutes(3);
        while (!condition())
        {
            Assert.True(DateTime.UtcNow < deadline, "等待模式切换完成超时。");
            await ShellTestHost.DrainAsync(300);
        }

        await ShellTestHost.DrainAsync();
    }

    private static void VerifyPageContent(ShellTestHost host, string key)
    {
        switch (key)
        {
            case "dashboard":
                Assert.Equal(7, Page<DashboardViewModel>(host).Devices.Count);
                Assert.Equal(4, host.FindVisuals<StatTile>().Count);
                Assert.Single(host.FindVisuals<SimRealToggle>());
                break;
            case "devices":
                Assert.Equal(7, Page<DeviceMonitorViewModel>(host).Devices.Count);
                Assert.NotNull(Page<DeviceMonitorViewModel>(host).SelectedDevice);
                break;
            case "camera":
                Assert.True(Page<CameraViewModel>(host).HasCamera);
                Assert.Single(host.FindVisuals<CameraViewport>());
                break;
            case "motion":
                Assert.Equal(3, Page<MotionViewModel>(host).Axes.Count);
                Assert.Equal(3, host.FindVisuals<AxisPositionPanel>().Count);
                Assert.NotNull(host.FindVisual<JogPanel>());
                break;
            case "io":
                Assert.NotEmpty(Page<IoViewModel>(host).Values);
                Assert.NotNull(host.FindVisual<IoMonitor>());
                break;
            case "process":
                Assert.NotEmpty(Page<ProcessViewModel>(host).Subsystems);
                Assert.NotEmpty(Page<ProcessViewModel>(host).Parameters);
                break;
            case "recipe":
                Assert.Equal(2, Page<RecipeViewModel>(host).Recipes.Count);
                Assert.NotNull(host.FindVisual<RecipeEditor>());
                break;
            case "alarm":
                Assert.Equal(3, host.FindVisuals<StatTile>().Count);
                break;
            case "trend":
                Assert.NotEmpty(Page<TrendViewModel>(host).Tags);
                Assert.NotNull(host.FindVisual<ChartHost>());
                break;
            case "secs":
                Assert.True(Page<SecsGemViewModel>(host).IsLinked);
                break;
            case "e84":
                Assert.Equal(10, Page<E84ViewModel>(host).Signals.Count);
                Assert.Equal(10, host.FindVisuals<LedToggle>().Count);
                break;
            case "settings":
                // 标题栏的全局开关 1 个 + 全局模式 1 个 + 每台设备 1 个
                Assert.Equal(7, Page<SettingsViewModel>(host).Devices.Count);
                Assert.Equal(9, host.FindVisuals<SimRealToggle>().Count);
                break;
        }
    }

    private static void AssertNoRawKeys(IEnumerable<string> texts, string context)
    {
        var raw = texts.Where(text => RawKeyPattern().IsMatch(text)).Distinct().ToList();
        Assert.True(raw.Count == 0, $"{context} 出现未本地化的词条键：{string.Join(" | ", raw)}");
    }

    private static void AssertShows(List<string> texts, string expected)
    {
        Assert.True(texts.Contains(expected), $"界面应显示“{expected}”。实际可见文本：{string.Join(" | ", texts.Distinct())}");
    }

    private static void AssertClean(ShellTestHost host)
    {
        host.FlushDiagnostics();
        Assert.True(host.UnhandledExceptions.Count == 0, "出现未处理异常：" + string.Join(Environment.NewLine, host.UnhandledExceptions.Select(exception => exception.ToString())));
        Assert.True(host.BindingErrors.Count == 0, "出现数据绑定错误：" + string.Join(Environment.NewLine, host.BindingErrors.Distinct()));
    }
}
