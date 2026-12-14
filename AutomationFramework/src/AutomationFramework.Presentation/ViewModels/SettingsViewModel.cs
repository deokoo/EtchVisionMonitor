using System.Collections.ObjectModel;
using AutomationFramework.Application.Services;
using AutomationFramework.Controls.Localization;
using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AutomationFramework.Presentation.ViewModels;

/// <summary>系统设置视图模型：主题、语言、全局模式、单设备模式覆盖与运行环境信息。</summary>
public partial class SettingsViewModel : PageViewModelBase
{
    private readonly IThemeService _themeService;
    private readonly ILocalizationService _localization;
    private readonly IDeviceModePolicy _modePolicy;
    private readonly DeviceManager _deviceManager;
    private readonly IDeviceRegistry _registry;
    private readonly IUserSession _userSession;
    private readonly AppConfiguration _configuration;

    public SettingsViewModel(
        IThemeService themeService,
        ILocalizationService localizationService,
        IDeviceModePolicy modePolicy,
        DeviceManager deviceManager,
        IDeviceRegistry registry,
        IUserSession userSession,
        AppConfiguration configuration)
    {
        _themeService = themeService;
        _localization = localizationService;
        _modePolicy = modePolicy;
        _deviceManager = deviceManager;
        _registry = registry;
        _userSession = userSession;
        _configuration = configuration;
        SelectedTheme = themeService.CurrentTheme;
        SelectedLanguage = localizationService.CurrentLanguage;
        GlobalMode = modePolicy.GlobalMode;
    }

    public override string TitleKey => "Page.Settings";

    public ObservableCollection<DeviceItemViewModel> Devices { get; } = new();



    [ObservableProperty]
    private AppTheme selectedTheme;

    [ObservableProperty]
    private AppLanguage selectedLanguage;

    [ObservableProperty]
    private DeviceMode globalMode;

    [ObservableProperty]
    private bool isSwitching;

    [ObservableProperty]
    private string applicationName = string.Empty;

    [ObservableProperty]
    private string runtimeText = string.Empty;

    [ObservableProperty]
    private string deviceCountText = string.Empty;

    [ObservableProperty]
    private string databaseText = string.Empty;

    [ObservableProperty]
    private string userName = string.Empty;

    [ObservableProperty]
    private string permissionText = string.Empty;

    [ObservableProperty]
    private string pluginCountText = string.Empty;

    partial void OnSelectedThemeChanged(AppTheme value)
    {
        if (value != _themeService.CurrentTheme)
        {
            _themeService.ChangeTheme(value);
            SetMessage(Loc.Instance.Format("Message.ThemeChanged", Loc.Instance.EnumText("AppTheme.", value)), MessageType.Success);
        }
    }

    partial void OnSelectedLanguageChanged(AppLanguage value)
    {
        if (value != _localization.CurrentLanguage)
        {
            _localization.ChangeLanguage(value);
        }
    }

    protected override async Task RefreshCoreAsync()
    {
        SelectedTheme = _themeService.CurrentTheme;
        SelectedLanguage = _localization.CurrentLanguage;
        GlobalMode = _modePolicy.GlobalMode;
        IsSwitching = _deviceManager.IsSwitching;

        var statusResult = await _registry.GetAllStatusAsync();
        if (statusResult.IsSuccess && statusResult.Value is not null)
        {
            DeviceListBuilder.Synchronize(Devices, statusResult.Value, _registry, _deviceManager, _modePolicy, SetMessage);
        }

        DeviceCountText = Loc.Instance.Format("Settings.DeviceCount", Devices.Count);
        ApplicationName = _configuration.ApplicationName;
        RuntimeText = $".NET {Environment.Version}  ·  {Environment.OSVersion}";
        DatabaseText = _configuration.Database.ConnectionString;
        var user = _userSession.CurrentUser;
        UserName = user?.UserName ?? Loc.Instance["User.Anonymous"];
        PermissionText = Loc.Instance.EnumText("PermissionLevel.", user?.Permission ?? PermissionLevel.Operator);
        PluginCountText = Loc.Instance.Format("Settings.PluginCount",
            _configuration.Plugins.Count(plugin => plugin.Enabled),
            _configuration.Plugins.Count);
    }

    [RelayCommand]
    private async Task ChangeGlobalModeAsync(DeviceMode? mode)
    {
        if (mode is null || IsSwitching)
        {
            return;
        }

        IsSwitching = true;
        try
        {
            var result = await _deviceManager.SwitchGlobalModeAsync(mode.Value, Loc.Instance["Mode.FromSettings"]);
            Report(result);
            await RefreshCoreAsync();
        }
        finally
        {
            IsSwitching = false;
        }
    }
}
