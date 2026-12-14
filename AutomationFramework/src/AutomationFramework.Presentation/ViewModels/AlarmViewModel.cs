using System.Collections.ObjectModel;
using AutomationFramework.Application.Services;
using AutomationFramework.Controls.Localization;
using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;
using AutomationFramework.Core.Services;
using AutomationFramework.Presentation.Models;
using AutomationFramework.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AutomationFramework.Presentation.ViewModels;

/// <summary>报警中心视图模型：活动/历史报警列表、确认、清除，以及用于联调界面的演示报警。</summary>
public partial class AlarmViewModel : PageViewModelBase
{
    private readonly AlarmService _alarms;
    private readonly IAlarmSink _alarmSink;
    private readonly IUserSession _userSession;

    public AlarmViewModel(AlarmService alarms, IAlarmSink alarmSink, IUserSession userSession)
    {
        _alarms = alarms;
        _alarmSink = alarmSink;
        _userSession = userSession;
    }

    public override string TitleKey => "Page.Alarm";

    public ObservableCollection<AlarmItemViewModel> Alarms { get; } = new();

    [ObservableProperty]
    private AlarmItemViewModel? selectedAlarm;

    [ObservableProperty]
    private AlarmEvent? primaryAlarm;

    [ObservableProperty]
    private string summaryText = string.Empty;

    [ObservableProperty]
    private string criticalCountText = "0";

    [ObservableProperty]
    private string warningCountText = "0";

    [ObservableProperty]
    private string activeCountText = "0";

    [ObservableProperty]
    private bool showHistory;

    partial void OnShowHistoryChanged(bool value) => _ = RefreshAsync();

    protected override async Task RefreshCoreAsync()
    {
        var result = ShowHistory
            ? await _alarmSink.QueryAsync(DateTimeOffset.Now.AddDays(-1), DateTimeOffset.Now.AddMinutes(1))
            : await _alarms.GetActiveAsync();

        if (!result.IsSuccess || result.Value is null)
        {
            SetMessage(result.Message, MessageType.Warning);
            return;
        }

        var ordered = result.Value
            .OrderByDescending(alarm => alarm.Level)
            .ThenByDescending(alarm => alarm.RaisedAt)
            .ToList();

        CollectionSync.Synchronize(
            Alarms,
            ordered,
            alarm => alarm.Id,
            item => item.Id,
            alarm => new AlarmItemViewModel(alarm),
            (item, alarm) => item.Alarm = alarm);

        PrimaryAlarm = ordered.FirstOrDefault(alarm => alarm.State == AlarmState.Active);
        ActiveCountText = ordered.Count(alarm => alarm.State == AlarmState.Active).ToString();
        CriticalCountText = ordered.Count(alarm => alarm.Level is AlarmLevel.Critical or AlarmLevel.Fatal).ToString();
        WarningCountText = ordered.Count(alarm => alarm.Level == AlarmLevel.Warning).ToString();
        SummaryText = Loc.Instance.Format(ShowHistory ? "Alarm.HistoryCount" : "Alarm.ListCount", ordered.Count);
    }

    [RelayCommand]
    private async Task AcknowledgeAsync()
    {
        if (SelectedAlarm is null)
        {
            SetMessage(Loc.Instance["Alarm.SelectFirst"], MessageType.Warning);
            return;
        }

        await RunBusyAsync(async () =>
        {
            Report(await _alarms.AcknowledgeAsync(SelectedAlarm.Id, CurrentUser));
            await RefreshCoreAsync();
        });
    }

    [RelayCommand]
    private async Task ClearAsync()
    {
        if (SelectedAlarm is null)
        {
            SetMessage(Loc.Instance["Alarm.SelectFirst"], MessageType.Warning);
            return;
        }

        await RunBusyAsync(async () =>
        {
            Report(await _alarms.ClearAsync(SelectedAlarm.Id, CurrentUser));
            SelectedAlarm = null;
            await RefreshCoreAsync();
        });
    }

    [RelayCommand]
    private async Task AcknowledgeAllAsync()
    {
        await RunBusyAsync(async () =>
        {
            foreach (var alarm in Alarms.Where(item => !item.IsAcknowledged).ToList())
            {
                await _alarms.AcknowledgeAsync(alarm.Id, CurrentUser);
            }

            SetMessage(Loc.Instance["Alarm.AllAcknowledged"], MessageType.Success);
            await RefreshCoreAsync();
        });
    }

    [RelayCommand]
    private async Task RaiseDemoAsync(string? levelText)
    {
        var level = string.Equals(levelText, "Critical", StringComparison.OrdinalIgnoreCase)
            ? AlarmLevel.Critical
            : AlarmLevel.Warning;
        var deviceId = Alarms.FirstOrDefault()?.Alarm.DeviceId;

        await RunBusyAsync(async () =>
        {
            var result = await _alarms.RaiseAsync(
                level == AlarmLevel.Critical ? "DEMO-C01" : "DEMO-W01",
                Loc.Instance[level == AlarmLevel.Critical ? "Alarm.DemoCritical" : "Alarm.DemoWarning"],
                level,
                deviceId,
                Loc.Instance["Alarm.DemoSource"]);
            Report(result);
            await RefreshCoreAsync();
        });
    }

    private string CurrentUser => _userSession.CurrentUser?.UserName ?? "operator";
}
