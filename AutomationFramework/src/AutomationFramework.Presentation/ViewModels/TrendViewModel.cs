using System.Collections.ObjectModel;
using System.Globalization;
using AutomationFramework.Controls.Localization;
using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Models;
using AutomationFramework.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AutomationFramework.Presentation.ViewModels;

/// <summary>数据趋势视图模型：实时采样工艺遥测，滚动显示最近 N 个点并周期写入历史库。</summary>
public partial class TrendViewModel : PageViewModelBase
{
    private const int Capacity = 180;
    private const int HistoryWriteIntervalTicks = 5;

    private readonly IDeviceRegistry _registry;
    private readonly IDataLogger _logger;
    private readonly Dictionary<string, List<double>> _series = new(StringComparer.OrdinalIgnoreCase);
    private int _tick;

    public TrendViewModel(IDeviceRegistry devices, IDataLogger logger)
    {
        _registry = devices;
        _logger = logger;
        ChartTitle = Loc.Instance["Trend.LiveTitle"];
    }

    public override string TitleKey => "Page.Trend";

    public ObservableCollection<TrendTagItemViewModel> Tags { get; } = new();

    [ObservableProperty]
    private TrendTagItemViewModel? selectedTag;

    [ObservableProperty]
    private double[] values = Array.Empty<double>();

    [ObservableProperty]
    private string chartTitle = string.Empty;

    [ObservableProperty]
    private string statsText = string.Empty;

    [ObservableProperty]
    private bool isPaused;

    [ObservableProperty]
    private bool hasData;

    partial void OnSelectedTagChanged(TrendTagItemViewModel? value) => Publish();

    protected override async Task RefreshCoreAsync()
    {
        if (IsPaused)
        {
            return;
        }

        var discovered = new List<(string Key, string Subsystem)>();
        var latest = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        foreach (var subsystem in _registry.Devices.OfType<IProcessSubsystem>())
        {
            var result = await subsystem.ReadTelemetryAsync();
            if (!result.IsSuccess || result.Value is null)
            {
                continue;
            }

            foreach (var pair in result.Value.Values)
            {
                if (pair.Key == "Enabled")
                {
                    continue;
                }

                var key = $"{subsystem.Id}.{pair.Key}";
                discovered.Add((key, subsystem.Name));
                latest[key] = pair.Value;
            }
        }

        CollectionSync.Synchronize(
            Tags,
            discovered,
            item => item.Key,
            tag => tag.Key,
            item => new TrendTagItemViewModel(item.Key, item.Subsystem),
            (_, _) => { });

        SelectedTag ??= Tags.FirstOrDefault();

        foreach (var pair in latest)
        {
            if (!_series.TryGetValue(pair.Key, out var buffer))
            {
                buffer = new List<double>(Capacity);
                _series[pair.Key] = buffer;
            }

            buffer.Add(pair.Value);
            if (buffer.Count > Capacity)
            {
                buffer.RemoveAt(0);
            }
        }

        if (latest.Count > 0 && ++_tick % HistoryWriteIntervalTicks == 0)
        {
            var record = new DataRecord
            {
                Category = "process",
                Values = latest,
                Tags = new Dictionary<string, string?> { ["Source"] = "TrendSampler" }
            };

            _ = WriteHistoryAsync(record);
        }

        Publish();
    }

    private async Task WriteHistoryAsync(DataRecord record)
    {
        try
        {
            await _logger.WriteAsync(record);
        }
        catch (Exception)
        {
            // 历史写入失败不影响实时曲线。
        }
    }

    private void Publish()
    {
        var key = SelectedTag?.Key;
        if (key is null || !_series.TryGetValue(key, out var buffer) || buffer.Count == 0)
        {
            HasData = false;
            StatsText = Loc.Instance["Trend.Waiting"];
            return;
        }

        Values = buffer.ToArray();
        HasData = true;
        ChartTitle = SelectedTag?.LabelText ?? key;
        StatsText = string.Format(
            CultureInfo.CurrentCulture,
            Loc.Instance["Trend.Stats"],
            buffer[^1],
            buffer.Min(),
            buffer.Max(),
            buffer.Average(),
            buffer.Count);
    }

    [RelayCommand]
    private void TogglePause() => IsPaused = !IsPaused;

    [RelayCommand]
    private void Clear()
    {
        foreach (var buffer in _series.Values)
        {
            buffer.Clear();
        }

        Publish();
    }
}
