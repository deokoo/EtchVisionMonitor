using System.Collections.ObjectModel;
using AutomationFramework.Application.Services;
using AutomationFramework.Controls.Localization;
using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;
using AutomationFramework.Core.Results;
using AutomationFramework.Core.Services;
using AutomationFramework.Presentation.Models;
using AutomationFramework.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AutomationFramework.Presentation.ViewModels;

/// <summary>总览视图模型：KPI 磁贴、设备卡片、工艺快照与活动报警，进入页面即加载并每秒刷新。</summary>
public partial class DashboardViewModel : PageViewModelBase
{
    private readonly IDeviceRegistry _registry;
    private readonly EquipmentController _equipment;
    private readonly AlarmService _alarms;
    private readonly IAlarmSink _alarmSink;
    private readonly DeviceManager _deviceManager;
    private readonly IDeviceModePolicy _modePolicy;
    private readonly IUserSession _userSession;

    public DashboardViewModel(
        IDeviceRegistry registry,
        EquipmentController equipment,
        AlarmService alarms,
        IAlarmSink alarmSink,
        DeviceManager deviceManager,
        IDeviceModePolicy modePolicy,
        IUserSession userSession)
    {
        _registry = registry;
        _equipment = equipment;
        _alarms = alarms;
        _alarmSink = alarmSink;
        _deviceManager = deviceManager;
        _modePolicy = modePolicy;
        _userSession = userSession;
        AlarmSummaryText = Loc.Instance.Format("Alarm.ActiveCount", 0);
    }

    public override string TitleKey => "Page.Dashboard";

    public ObservableCollection<DeviceItemViewModel> Devices { get; } = new();

    public ObservableCollection<ProcessGaugeData> Gauges { get; } = new();

    public ObservableCollection<AlarmEvent> ActiveAlarms { get; } = new();

    [ObservableProperty]
    private string totalCount = "0";

    [ObservableProperty]
    private string connectedCount = "0";

    [ObservableProperty]
    private string runningCount = "0";

    [ObservableProperty]
    private string alarmCount = "0";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(EquipmentStateText))]
    private DeviceState equipmentState = DeviceState.Unknown;

    [ObservableProperty]
    private string equipmentStateText = string.Empty;

    [ObservableProperty]
    private AlarmEvent? primaryAlarm;

    [ObservableProperty]
    private string alarmSummaryText = string.Empty;

    [ObservableProperty]
    private bool hasGauges;

    protected override async Task RefreshCoreAsync()
    {
        var statusResult = await _registry.GetAllStatusAsync();
        if (statusResult.IsSuccess && statusResult.Value is not null)
        {
            DeviceListBuilder.Synchronize(Devices, statusResult.Value, _registry, _deviceManager, _modePolicy, SetMessage);
            TotalCount = Devices.Count.ToString();
            ConnectedCount = Devices.Count(device => device.IsConnected).ToString();
            RunningCount = Devices.Count(device => device.State == DeviceState.Running).ToString();
            EquipmentState = Devices.Any(device => device.State is DeviceState.Alarm or DeviceState.Error or DeviceState.EmergencyStop)
                ? DeviceState.Alarm
                : Devices.Count > 0 && Devices.All(device => device.IsConnected)
                    ? DeviceState.Running
                    : Devices.Count > 0 && Devices.All(device => device.ConnectionState == DeviceConnectionState.Disconnected)
                        ? DeviceState.Idle
                        : DeviceState.Unknown;
            EquipmentStateText = Loc.Instance.EnumText("DeviceState.", EquipmentState);
        }
        else if (!statusResult.IsSuccess)
        {
            SetMessage(statusResult.Message, MessageType.Warning);
        }

        await RefreshGaugesAsync();
        await RefreshAlarmsAsync();
    }

    private async Task RefreshGaugesAsync()
    {
        var snapshots = new List<(string Subsystem, ProcessTelemetry Telemetry)>();
        foreach (var subsystem in _registry.Devices.OfType<IProcessSubsystem>())
        {
            var result = await subsystem.ReadTelemetryAsync();
            if (result.IsSuccess && result.Value is not null)
            {
                snapshots.Add((subsystem.Name, result.Value));
            }
        }

        var keys = snapshots
            .SelectMany(snapshot => snapshot.Telemetry.Values
                .Where(pair => !pair.Key.EndsWith(".Readback", StringComparison.OrdinalIgnoreCase) && pair.Key != "Enabled")
                .Select(pair => new GaugeSnapshot(snapshot.Subsystem, pair.Key, pair.Value)))
            .Take(4)
            .ToList();

        CollectionSync.Synchronize(
            Gauges,
            keys,
            snapshot => snapshot.Subsystem + "|" + snapshot.Key,
            gauge => gauge.ParameterName,
            snapshot => new ProcessGaugeData
            {
                Title = $"{snapshot.Subsystem} · {snapshot.Key}",
                ParameterName = snapshot.Subsystem + "|" + snapshot.Key,
                Maximum = 100
            },
            (gauge, snapshot) =>
            {
                gauge.Value = snapshot.Value;
                gauge.Target = snapshot.Value;
                if (snapshot.Value > gauge.Maximum)
                {
                    gauge.Maximum = snapshot.Value * 1.2;
                }
            });

        HasGauges = Gauges.Count > 0;
    }

    private async Task RefreshAlarmsAsync()
    {
        var result = await _alarmSink.GetActiveAsync();
        if (!result.IsSuccess || result.Value is null)
        {
            return;
        }

        var ordered = result.Value.OrderByDescending(alarm => alarm.Level).ThenByDescending(alarm => alarm.RaisedAt).ToList();
        CollectionSync.Synchronize(ActiveAlarms, ordered, alarm => alarm.Id, alarm => alarm.Id, alarm => alarm, (_, _) => { });
        PrimaryAlarm = ActiveAlarms.FirstOrDefault();
        AlarmCount = ActiveAlarms.Count.ToString();
        AlarmSummaryText = Loc.Instance.Format("Alarm.ActiveCount", ActiveAlarms.Count);
    }

    [RelayCommand]
    private Task ConnectAllAsync() => RunEquipmentAsync(() => _equipment.ConnectAllAsync());

    [RelayCommand]
    private Task StartAllAsync() => RunEquipmentAsync(() => _equipment.StartAllAsync());

    [RelayCommand]
    private Task StopAllAsync() => RunEquipmentAsync(() => _equipment.StopAllAsync());

    [RelayCommand]
    private Task ReloadAsync() => RunBusyAsync(RefreshCoreAsync);

    [RelayCommand]
    private async Task AcknowledgeAlarmAsync(AlarmEvent? alarm)
    {
        if (alarm is null)
        {
            return;
        }

        Report(await _alarms.AcknowledgeAsync(alarm.Id, _userSession.CurrentUser?.UserName ?? "operator"));
    }

    [RelayCommand]
    private async Task ClearAlarmAsync(AlarmEvent? alarm)
    {
        if (alarm is null)
        {
            return;
        }

        Report(await _alarms.ClearAsync(alarm.Id, _userSession.CurrentUser?.UserName ?? "operator"));
    }

    private async Task RunEquipmentAsync(Func<Task<Result>> operation)
    {
        await RunBusyAsync(async () =>
        {
            var result = await operation();
            Report(result);
            await RefreshCoreAsync();
        });
    }

    private readonly record struct GaugeSnapshot(string Subsystem, string Key, double Value);
}
