using System.Collections.ObjectModel;
using AutomationFramework.Controls.Localization;
using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;
using AutomationFramework.Presentation.Services;
using AutomationFramework.Core.Results;
using AutomationFramework.Presentation.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AutomationFramework.Presentation.ViewModels;

/// <summary>工艺子系统条目：名称、类型、状态与使能/禁用命令。</summary>
public sealed partial class ProcessSubsystemItemViewModel : ObservableObject
{
    public Func<Task<Result>>? Enable { get; set; }

    public Func<Task<Result>>? Disable { get; set; }

    [ObservableProperty]
    private string name = string.Empty;

    [ObservableProperty]
    private string id = string.Empty;

    [ObservableProperty]
    private string typeText = string.Empty;

    [ObservableProperty]
    private string stateText = string.Empty;

    [ObservableProperty]
    private bool isEnabled;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    private bool isBusy;

    public bool IsIdle => !IsBusy;

    [RelayCommand]
    private async Task ToggleEnabledAsync()
    {
        var operation = IsEnabled ? Disable : Enable;
        if (operation is null)
        {
            return;
        }

        await RunAsync(operation);
    }

    [RelayCommand]
    private Task EnableAsync() => Enable is null || IsBusy ? Task.CompletedTask : RunAsync(Enable);

    [RelayCommand]
    private Task DisableAsync() => Disable is null || IsBusy ? Task.CompletedTask : RunAsync(Disable);

    private async Task RunAsync(Func<Task<Result>> operation)
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        try
        {
            await operation();
        }
        finally
        {
            IsBusy = false;
        }
    }
}

/// <summary>工艺参数视图模型：按子系统列出设定值（可编辑下发）与回读值（仪表显示）。</summary>
public partial class ProcessViewModel : PageViewModelBase
{
    private static readonly TimeSpan OperationTimeout = TimeSpan.FromSeconds(5);

    private readonly IDeviceRegistry _registry;

    public ProcessViewModel(IDeviceRegistry devices)
    {
        _registry = devices;
    }

    public override string TitleKey => "Page.Process";

    public ObservableCollection<ProcessSubsystemItemViewModel> Subsystems { get; } = new();

    public ObservableCollection<ProcessGaugeData> Parameters { get; } = new();

    [ObservableProperty]
    private bool hasSubsystems;

    protected override async Task RefreshCoreAsync()
    {
        var subsystems = _registry.Devices.OfType<IProcessSubsystem>().ToList();
        CollectionSync.Synchronize(
            Subsystems,
            subsystems,
            subsystem => subsystem.Id,
            item => item.Id,
            subsystem => new ProcessSubsystemItemViewModel(),
            (item, subsystem) =>
            {
                item.Id = subsystem.Id;
                item.Name = subsystem.Name;
                item.TypeText = Loc.Instance.EnumText("ProcessSubsystemType.", subsystem.Type);
                item.StateText = Loc.Instance.EnumText("DeviceState.", subsystem.State);
                item.IsEnabled = subsystem.State == DeviceState.Running;
                item.Enable = async () => await subsystem.EnableAsync().WaitAsync(OperationTimeout);
                item.Disable = async () => await subsystem.DisableAsync().WaitAsync(OperationTimeout);
            });

        HasSubsystems = Subsystems.Count > 0;

        var rows = new List<ParameterRow>();
        foreach (var subsystem in subsystems)
        {
            var telemetry = await subsystem.ReadTelemetryAsync().WaitAsync(OperationTimeout);
            if (!telemetry.IsSuccess || telemetry.Value is null)
            {
                continue;
            }

            foreach (var pair in telemetry.Value.Values)
            {
                if (pair.Key.EndsWith(".Readback", StringComparison.OrdinalIgnoreCase) || pair.Key == "Enabled")
                {
                    continue;
                }

                telemetry.Value.Values.TryGetValue(pair.Key + ".Readback", out var readback);
                rows.Add(new ParameterRow(subsystem, pair.Key, pair.Value, readback));
            }
        }

        CollectionSync.Synchronize(
            Parameters,
            rows,
            row => row.Subsystem.Id + "|" + row.Key,
            item => item.ParameterName,
            row => new ProcessGaugeData
            {
                Title = row.Key,
                ParameterName = row.Subsystem.Id + "|" + row.Key,
                Minimum = 0,
                Maximum = Math.Max(100, row.Value * 1.25),
                Target = row.Value,
                PendingTarget = row.Value,
                Value = row.Readback,
                IsSettable = true,
                Apply = value => row.Subsystem.SetParameterAsync(row.Key, value)
            },
            (item, row) =>
            {
                item.Value = row.Readback;
                item.Target = row.Value;
                if (row.Value > item.Maximum)
                {
                    item.Maximum = row.Value * 1.25;
                }
            });
    }

    private sealed record ParameterRow(IProcessSubsystem Subsystem, string Key, double Value, double Readback);
}
