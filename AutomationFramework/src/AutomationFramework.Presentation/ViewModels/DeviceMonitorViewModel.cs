using System.Collections.ObjectModel;
using AutomationFramework.Application.Services;
using AutomationFramework.Controls.Localization;
using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;
using AutomationFramework.Core.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AutomationFramework.Presentation.ViewModels;

/// <summary>设备监控视图模型：左侧设备列表，右侧选中设备的详细信息与操作。</summary>
public partial class DeviceMonitorViewModel : PageViewModelBase
{
    private readonly IDeviceRegistry _registry;
    private readonly EquipmentController _equipment;
    private readonly DeviceManager _deviceManager;
    private readonly IDeviceModePolicy _modePolicy;

    public DeviceMonitorViewModel(
        IDeviceRegistry registry,
        EquipmentController equipment,
        DeviceManager deviceManager,
        IDeviceModePolicy modePolicy)
    {
        _registry = registry;
        _equipment = equipment;
        _deviceManager = deviceManager;
        _modePolicy = modePolicy;
    }

    public override string TitleKey => "Page.Devices";

    public ObservableCollection<DeviceItemViewModel> Devices { get; } = new();

    [ObservableProperty]
    private DeviceItemViewModel? selectedDevice;

    [ObservableProperty]
    private string summaryText = string.Empty;

    protected override async Task RefreshCoreAsync()
    {
        var statusResult = await _registry.GetAllStatusAsync();
        if (!statusResult.IsSuccess || statusResult.Value is null)
        {
            SetMessage(statusResult.Message, MessageType.Warning);
            return;
        }

        DeviceListBuilder.Synchronize(Devices, statusResult.Value, _registry, _deviceManager, _modePolicy, SetMessage);
        SelectedDevice ??= Devices.FirstOrDefault();
        SummaryText = Loc.Instance.Format(
            "Devices.Summary",
            Devices.Count,
            Devices.Count(device => device.IsConnected),
            Devices.Count(device => device.State == DeviceState.Running));
    }

    [RelayCommand]
    private Task ConnectAllAsync() => RunEquipmentAsync(() => _equipment.ConnectAllAsync());

    [RelayCommand]
    private Task StartAllAsync() => RunEquipmentAsync(() => _equipment.StartAllAsync());

    [RelayCommand]
    private Task StopAllAsync() => RunEquipmentAsync(() => _equipment.StopAllAsync());

    [RelayCommand]
    private Task ReloadAsync() => RunBusyAsync(RefreshCoreAsync);

    private async Task RunEquipmentAsync(Func<Task<Core.Results.Result>> operation)
    {
        await RunBusyAsync(async () =>
        {
            Report(await operation());
            await RefreshCoreAsync();
        });
    }
}
