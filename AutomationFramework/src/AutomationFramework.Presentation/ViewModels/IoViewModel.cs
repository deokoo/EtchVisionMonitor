using System.Collections.ObjectModel;
using AutomationFramework.Controls.Localization;
using AutomationFramework.Core.Abstractions;
using AutomationFramework.Presentation.Services;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AutomationFramework.Presentation.ViewModels;

/// <summary>IO 监控视图模型：数字/模拟点实时值，数字输出可点击切换，模拟输出可写入。</summary>
public partial class IoViewModel : PageViewModelBase
{
    private static readonly TimeSpan OperationTimeout = TimeSpan.FromSeconds(5);

    private readonly IDeviceRegistry _registry;

    public IoViewModel(IDeviceRegistry devices)
    {
        _registry = devices;
    }

    public override string TitleKey => "Page.Io";

    public ObservableCollection<IoPointItemViewModel> Values { get; } = new();

    [ObservableProperty]
    private string moduleName = string.Empty;

    [ObservableProperty]
    private bool hasModule;

    [ObservableProperty]
    private string summaryText = string.Empty;

    [ObservableProperty]
    private double analogOutputValue = 5;

    private IIoModule? ResolveModule() => _registry.Devices.OfType<IIoModule>().FirstOrDefault();

    protected override async Task RefreshCoreAsync()
    {
        var module = ResolveModule();
        if (module is null)
        {
            HasModule = false;
            ModuleName = Loc.Instance["Io.NotConfigured"];
            Values.Clear();
            return;
        }

        HasModule = true;
        ModuleName = module.Name;

        var result = await module.ReadAllAsync().WaitAsync(OperationTimeout);
        if (!result.IsSuccess || result.Value is null)
        {
            SetMessage(result.Message, MessageType.Warning);
            return;
        }

        var lookup = result.Value.ToDictionary(value => value.Address, value => value, StringComparer.OrdinalIgnoreCase);
        var rows = module.Points
            .Select(point => new IoRow(point, lookup.TryGetValue(point.Address, out var value) ? value : null))
            .ToList();

        CollectionSync.Synchronize(
            Values,
            rows,
            row => row.Point.Address,
            item => item.Address,
            row => new IoPointItemViewModel(row.Point, ResolveModule),
            (item, row) =>
            {
                if (row.Value is not null)
                {
                    item.Update(row.Value);
                }
            });

        SummaryText = Loc.Instance.Format(
            "Io.Summary",
            Values.Count(item => item.IsDigital),
            Values.Count(item => !item.IsDigital),
            Values.Count(item => item.IsOn));
    }

    [RelayCommand]
    private async Task WriteAnalogAsync()
    {
        if (ResolveModule() is not { } module)
        {
            return;
        }

        var target = module.Points.FirstOrDefault(point => point.Type == IoPointType.AnalogOutput);
        if (target is null)
        {
            SetMessage(Loc.Instance["Io.NoAnalogOutput"], MessageType.Warning);
            return;
        }

        await RunBusyAsync(async () => Report(await module.WriteAnalogAsync(target.Address, AnalogOutputValue).WaitAsync(OperationTimeout)));
    }

    private readonly record struct IoRow(IoPoint Point, IoValue? Value);
}
