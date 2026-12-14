using System.Collections.ObjectModel;
using System.Windows.Threading;
using AutomationFramework.Application.Services;
using AutomationFramework.Controls.Localization;
using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;
using AutomationFramework.Core.Results;
using AutomationFramework.Core.Services;
using AutomationFramework.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;

namespace AutomationFramework.Presentation.ViewModels;

/// <summary>
/// 主窗口视图模型：负责页面导航、页面生命周期、全局主题/语言/模式切换命令，以及状态栏与全局报警条数据。
/// </summary>
public partial class MainViewModel : ObservableObject, IDisposable
{
    private static readonly IReadOnlyDictionary<string, Type> PageTypes =
        new Dictionary<string, Type>(StringComparer.OrdinalIgnoreCase)
        {
            ["dashboard"] = typeof(DashboardViewModel),
            ["devices"] = typeof(DeviceMonitorViewModel),
            ["camera"] = typeof(CameraViewModel),
            ["motion"] = typeof(MotionViewModel),
            ["io"] = typeof(IoViewModel),
            ["process"] = typeof(ProcessViewModel),
            ["recipe"] = typeof(RecipeViewModel),
            ["alarm"] = typeof(AlarmViewModel),
            ["trend"] = typeof(TrendViewModel),
            ["secs"] = typeof(SecsGemViewModel),
            ["e84"] = typeof(E84ViewModel),
            ["settings"] = typeof(SettingsViewModel)
        };

    private readonly IServiceProvider _services;
    private readonly IThemeService _themeService;
    private readonly ILocalizationService _localization;
    private readonly IDeviceModePolicy _modePolicy;
    private readonly DeviceManager _deviceManager;
    private readonly IDeviceRegistry _registry;
    private readonly AlarmService _alarms;
    private readonly IAlarmSink _alarmSink;
    private readonly IUserSession _userSession;
    private readonly DispatcherTimer _timer;
    private bool _navigating;
    private string? _pendingKey;
    private bool _disposed;

    public MainViewModel(
        IServiceProvider services,
        IThemeService themeService,
        ILocalizationService localizationService,
        IDeviceModePolicy modePolicy,
        DeviceManager deviceManager,
        IDeviceRegistry registry,
        AlarmService alarms,
        IAlarmSink alarmSink,
        IUserSession userSession)
    {
        _services = services;
        _themeService = themeService;
        _localization = localizationService;
        _modePolicy = modePolicy;
        _deviceManager = deviceManager;
        _registry = registry;
        _alarms = alarms;
        _alarmSink = alarmSink;
        _userSession = userSession;

        CurrentTheme = _themeService.CurrentTheme;
        CurrentLanguage = _localization.CurrentLanguage;
        GlobalMode = _modePolicy.GlobalMode;
        UserName = ResolveUserName();
        StatusText = Loc.Instance["Status.Ready"];

        _localization.LanguageChanged += OnLanguageChanged;
        _modePolicy.ModeChanged += OnDeviceModeChanged;
        _deviceManager.ModeSwitchCompleted += OnModeSwitchCompleted;
        _userSession.UserChanged += OnUserChanged;

        _timer = new DispatcherTimer(DispatcherPriority.Background, Dispatcher.CurrentDispatcher)
        {
            Interval = TimeSpan.FromSeconds(1)
        };
        _timer.Tick += OnTimerTick;
        _timer.Start();

        _ = NavigateCoreAsync("dashboard");
    }

    public ObservableCollection<AlarmEvent> ActiveAlarms { get; } = new();

    [ObservableProperty]
    private object? currentViewModel;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PageTitle), nameof(PageSubtitle))]
    private string currentKey = "dashboard";

    [ObservableProperty]
    private string statusText = string.Empty;

    [ObservableProperty]
    private string clockText = string.Empty;

    [ObservableProperty]
    private DeviceState equipmentState = DeviceState.Unknown;

    [ObservableProperty]
    private DeviceConnectionState connectionState = DeviceConnectionState.NotInitialized;

    [ObservableProperty]
    private DeviceMode globalMode;

    [ObservableProperty]
    private AppTheme currentTheme;

    [ObservableProperty]
    private AppLanguage currentLanguage;

    [ObservableProperty]
    private string userName = string.Empty;

    [ObservableProperty]
    private AlarmEvent? primaryAlarm;

    [ObservableProperty]
    private string alarmSummaryText = string.Empty;

    [ObservableProperty]
    private bool isSwitchingMode;

    public bool CanSwitchMode => !IsSwitchingMode;

    public string PageTitle => CurrentViewModel is PageViewModelBase page ? page.Title : string.Empty;

    public string PageSubtitle => CurrentViewModel is PageViewModelBase page ? page.Subtitle : string.Empty;

    [RelayCommand]
    private Task NavigateAsync(string? key)
    {
        if (string.IsNullOrWhiteSpace(key) ||
            !PageTypes.TryGetValue(key, out _) ||
            string.Equals(CurrentKey, key, StringComparison.OrdinalIgnoreCase) && CurrentViewModel is not null)
        {
            return Task.CompletedTask;
        }

        return NavigateCoreAsync(key);
    }

    [RelayCommand]
    private void ChangeTheme(AppTheme? theme)
    {
        if (theme is null)
        {
            return;
        }

        _themeService.ChangeTheme(theme.Value);
        CurrentTheme = theme.Value;
    }

    [RelayCommand]
    private void ChangeLanguage(AppLanguage? language)
    {
        if (language is null)
        {
            return;
        }

        CurrentLanguage = language.Value;
        _localization.ChangeLanguage(language.Value);
    }

    [RelayCommand]
    private async Task ChangeGlobalModeAsync(DeviceMode? mode)
    {
        if (mode is null || IsSwitchingMode)
        {
            return;
        }

        IsSwitchingMode = true;
        StatusText = Loc.Instance["Mode.Switching"];
        try
        {
            var result = await _deviceManager.SwitchGlobalModeAsync(mode.Value, Loc.Instance["Mode.FromShell"]);
            if (result.IsSuccess)
            {
                StatusText = string.IsNullOrWhiteSpace(result.Message)
                    ? Loc.Instance.Format("Mode.Switched", Loc.Instance.EnumText("DeviceMode.", mode.Value))
                    : result.Message;
            }
            else
            {
                StatusText = result.Message;
            }
        }
        catch (Exception exception)
        {
            StatusText = exception.Message;
        }
        finally
        {
            IsSwitchingMode = false;

            // 切换失败时策略未变化，强制把切换控件拉回到真实生效的模式。
            GlobalMode = _modePolicy.GlobalMode;
            OnPropertyChanged(nameof(GlobalMode));
        }
    }

    [RelayCommand]
    private async Task AcknowledgeAlarmAsync(AlarmEvent? alarm)
    {
        if (alarm is null)
        {
            return;
        }

        var result = await _alarms.AcknowledgeAsync(alarm.Id, ResolveUserName());
        StatusText = result.Message;
        await RefreshAlarmsAsync();
    }

    [RelayCommand]
    private async Task ClearAlarmAsync(AlarmEvent? alarm)
    {
        if (alarm is null)
        {
            return;
        }

        var result = await _alarms.ClearAsync(alarm.Id, ResolveUserName());
        StatusText = result.Message;
        await RefreshAlarmsAsync();
    }

    private async Task NavigateCoreAsync(string key)
    {
        if (_navigating)
        {
            // 当前导航尚未完成：只记住最后一次请求，完成后接着处理，避免点击被静默丢弃。
            _pendingKey = key;
            return;
        }

        _navigating = true;
        try
        {
            var target = key;
            while (target is not null)
            {
                _pendingKey = null;
                await NavigateToAsync(target);
                target = _pendingKey;
            }
        }
        finally
        {
            _navigating = false;
        }
    }

    private async Task NavigateToAsync(string key)
    {
        try
        {
            await DeactivateCurrentAsync();
            var viewModel = _services.GetRequiredService(PageTypes[key]);
            CurrentKey = key;
            CurrentViewModel = viewModel;
            if (viewModel is IPageLifecycle page)
            {
                await page.ActivateAsync();
            }
        }
        catch (Exception exception)
        {
            StatusText = exception.Message;
        }
    }

    /// <summary>重建当前页面（语言或设备模式变化后刷新全部文本与设备引用）。</summary>
    private async Task ReloadCurrentPageAsync()
    {
        if (CurrentKey is not null && PageTypes.TryGetValue(CurrentKey, out _))
        {
            await NavigateCoreAsync(CurrentKey);
        }
    }

    private async Task DeactivateCurrentAsync()
    {
        if (CurrentViewModel is null)
        {
            return;
        }

        var previous = CurrentViewModel;
        CurrentViewModel = null;
        try
        {
            if (previous is IPageLifecycle page)
            {
                await page.DeactivateAsync();
            }
        }
        catch (Exception exception)
        {
            StatusText = exception.Message;
        }
        finally
        {
            if (previous is IDisposable disposable)
            {
                disposable.Dispose();
            }
        }
    }

    private async void OnTimerTick(object? sender, EventArgs e)
    {
        if (_disposed)
        {
            return;
        }

        ClockText = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss");
        try
        {
            await RefreshStatusAsync();
            await RefreshAlarmsAsync();
        }
        catch (Exception exception)
        {
            StatusText = exception.Message;
        }
    }

    private async Task RefreshStatusAsync()
    {
        var devices = _registry.Devices;
        var states = new List<DeviceStatus>(devices.Count);
        var connections = new List<DeviceConnectionState>(devices.Count);
        foreach (var device in devices)
        {
            var status = await device.GetStatusAsync();
            if (status.IsSuccess && status.Value is not null)
            {
                states.Add(status.Value);
            }
            else
            {
                connections.Add(device.ConnectionState);
            }
        }

        connections.AddRange(states.Select(status => status.ConnectionState));
        ConnectionState = connections.Any(state => state == DeviceConnectionState.Fault)
            ? DeviceConnectionState.Fault
            : connections.Count > 0 && connections.All(state => state == DeviceConnectionState.Connected)
                ? DeviceConnectionState.Connected
                : connections.Any(state => state is DeviceConnectionState.Connecting or DeviceConnectionState.Reconnecting)
                    ? DeviceConnectionState.Connecting
                    : DeviceConnectionState.Disconnected;

        EquipmentState = states.Any(status => status.State is DeviceState.Alarm or DeviceState.Error or DeviceState.EmergencyStop)
            ? DeviceState.Alarm
            : states.Any(status => status.State == DeviceState.Running)
                ? DeviceState.Running
                : states.Count > 0 && states.All(status => status.State == DeviceState.Idle)
                    ? DeviceState.Idle
                    : DeviceState.Unknown;
    }

    private async Task RefreshAlarmsAsync()
    {
        var result = await _alarmSink.GetActiveAsync();
        if (!result.IsSuccess || result.Value is null)
        {
            return;
        }

        CollectionSync.Synchronize(
            ActiveAlarms,
            result.Value.OrderByDescending(alarm => alarm.Level).ThenByDescending(alarm => alarm.RaisedAt).ToList(),
            alarm => alarm.Id,
            alarm => alarm.Id,
            alarm => alarm,
            (_, _) => { });

        PrimaryAlarm = ActiveAlarms.FirstOrDefault();
        AlarmSummaryText = Loc.Instance.Format("Alarm.ActiveCount", ActiveAlarms.Count);
    }

    private void OnLanguageChanged(object? sender, AppLanguage language)
    {
        CurrentLanguage = language;
        UserName = ResolveUserName();
        StatusText = Loc.Instance["Status.Ready"];
        OnPropertyChanged(nameof(PageTitle));
        OnPropertyChanged(nameof(PageSubtitle));
        OnPropertyChanged(nameof(ConnectionState));
        OnPropertyChanged(nameof(GlobalMode));
        OnPropertyChanged(nameof(CurrentTheme));
        OnPropertyChanged(nameof(CurrentLanguage));
        AlarmSummaryText = Loc.Instance.Format("Alarm.ActiveCount", ActiveAlarms.Count);
        _ = ReloadCurrentPageAsync();
    }

    private void OnDeviceModeChanged(object? sender, DeviceModeChangedEventArgs args)
    {
        GlobalMode = _modePolicy.GlobalMode;
    }

    private void OnModeSwitchCompleted(object? sender, DeviceModeSwitchCompletedEventArgs args)
    {
        if (!args.IsSuccess)
        {
            StatusText = args.Message;
        }

        _ = ReloadCurrentPageAsync();
    }

    private void OnUserChanged(object? sender, UserInfo? user) => UserName = ResolveUserName();

    private string ResolveUserName() =>
        _userSession.CurrentUser?.UserName ?? Loc.Instance["User.Anonymous"];

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _timer.Stop();
        _timer.Tick -= OnTimerTick;

        _localization.LanguageChanged -= OnLanguageChanged;
        _modePolicy.ModeChanged -= OnDeviceModeChanged;
        _deviceManager.ModeSwitchCompleted -= OnModeSwitchCompleted;
        _userSession.UserChanged -= OnUserChanged;

        if (CurrentViewModel is IDisposable disposable)
        {
            disposable.Dispose();
        }

        CurrentViewModel = null;
    }
}
