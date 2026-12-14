using System.Collections.ObjectModel;
using AutomationFramework.Application.Services;
using AutomationFramework.Controls.Localization;
using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;
using AutomationFramework.Presentation.Services;
using AutomationFramework.Core.Results;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AutomationFramework.Presentation.ViewModels;

/// <summary>设备卡片条目：承载设备实时状态，并提供连接/断开/启动/停止与单设备模拟-真实切换命令。</summary>
public sealed partial class DeviceItemViewModel : ObservableObject
{
    private static readonly TimeSpan OperationTimeout = TimeSpan.FromSeconds(8);

    private readonly IDeviceRegistry _registry;
    private readonly DeviceManager _deviceManager;
    private readonly IDeviceModePolicy _modePolicy;
    private readonly Action<string, MessageType> _report;

    public DeviceItemViewModel(
        DeviceStatus status,
        IDeviceRegistry registry,
        DeviceManager deviceManager,
        IDeviceModePolicy modePolicy,
        Action<string, MessageType> report)
    {
        _registry = registry;
        _deviceManager = deviceManager;
        _modePolicy = modePolicy;
        _report = report;
        Id = status.Id;
        Apply(status);
    }

    [ObservableProperty]
    private string id = string.Empty;

    [ObservableProperty]
    private string name = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CategoryText), nameof(StatusLine))]
    private DeviceCategory category;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(StateText), nameof(StatusLine))]
    private DeviceState state;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ConnectionText), nameof(StatusLine), nameof(IsConnected))]
    private DeviceConnectionState connectionState;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ModeText))]
    private DeviceMode mode;

    [ObservableProperty]
    private bool isHealthy;

    [ObservableProperty]
    private string message = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsIdle))]
    private bool isBusy;

    [ObservableProperty]
    private bool hasOverride;

    /// <summary>扩展信息行：按稳定键原地更新，仅当取值变化时才通知界面，避免每秒整体重建列表。</summary>
    public ObservableCollection<DeviceDetailItemViewModel> Details { get; } = new();

    public bool IsConnected => ConnectionState == DeviceConnectionState.Connected;

    public bool IsIdle => !IsBusy;

    public string HealthyText => Loc.Instance[IsHealthy ? "Device.Healthy" : "Device.Unhealthy"];

    public string CategoryText => Loc.Instance.EnumText("DeviceCategory.", Category);

    public string StateText => Loc.Instance.EnumText("DeviceState.", State);

    public string ConnectionText => Loc.Instance.EnumText("DeviceConnectionState.", ConnectionState);

    public string ModeText => Loc.Instance.EnumText("DeviceMode.", Mode);

    public string StatusLine => $"{StateText} · {CategoryText}";

    /// <summary>用最新状态快照原地更新卡片。</summary>
    public void Apply(DeviceStatus status)
    {
        Name = status.Name;
        Category = status.Details.TryGetValue("Category", out var categoryText) &&
                   Enum.TryParse<DeviceCategory>(categoryText, true, out var parsed)
            ? parsed
            : Category;
        State = status.State;
        ConnectionState = status.ConnectionState;
        Mode = status.Mode;
        IsHealthy = status.IsHealthy;
        Message = status.Message;
        SynchronizeDetails(status.Details);
        HasOverride = _modePolicy.Overrides.ContainsKey(Id);
    }

    /// <summary>把最新明细按键合并进现有行：已有键仅更新变化的取值，新增键追加，消失的键移除。</summary>
    private void SynchronizeDetails(IReadOnlyDictionary<string, string?> details)
    {
        var index = 0;
        foreach (var pair in details)
        {
            var text = pair.Value ?? string.Empty;
            var existing = Details.FirstOrDefault(item => string.Equals(item.Key, pair.Key, StringComparison.Ordinal));
            if (existing is null)
            {
                Details.Insert(index, new DeviceDetailItemViewModel(pair.Key, text));
            }
            else
            {
                var oldIndex = Details.IndexOf(existing);
                if (oldIndex != index)
                {
                    Details.Move(oldIndex, index);
                }

                existing.Value = text;
            }

            index++;
        }

        while (Details.Count > index)
        {
            Details.RemoveAt(Details.Count - 1);
        }
    }

    [RelayCommand]
    private Task InitializeAsync() => ExecuteAsync(device => device.InitializeAsync());

    [RelayCommand]
    private Task ConnectAsync() => ExecuteAsync(device => device.ConnectAsync());

    [RelayCommand]
    private Task DisconnectAsync() => ExecuteAsync(device => device.DisconnectAsync());

    [RelayCommand]
    private Task StartAsync() => ExecuteAsync(device => device.StartAsync());

    [RelayCommand]
    private Task StopAsync() => ExecuteAsync(device => device.StopAsync());

    [RelayCommand]
    private Task ToggleModeAsync(DeviceMode? mode) =>
        mode is null ? Task.CompletedTask : SwitchModeAsync(mode.Value);

    [RelayCommand]
    private Task ClearOverrideAsync() => SwitchModeCoreAsync(() => _deviceManager.ClearDeviceModeAsync(Id));

    private Task SwitchModeAsync(DeviceMode mode) =>
        SwitchModeCoreAsync(() => _deviceManager.SwitchDeviceModeAsync(Id, mode));

    private async Task SwitchModeCoreAsync(Func<Task<Result>> action)
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var result = await action();
            _report(result.Message, result.IsSuccess ? MessageType.Success : MessageType.Warning);
        }
        catch (Exception exception)
        {
            _report($"{Name}：{exception.Message}", MessageType.Error);
        }
        finally
        {
            IsBusy = false;

            // 切换未生效（回退到原模式）时通知界面把开关拉回实际模式。
            OnPropertyChanged(nameof(Mode));
        }
    }

    private async Task ExecuteAsync(Func<IDevice, Task<Result>> operation)
    {
        if (IsBusy)
        {
            return;
        }

        IsBusy = true;
        try
        {
            var lookup = await _registry.GetAsync(Id);
            if (!lookup.IsSuccess || lookup.Value is null)
            {
                _report(lookup.Message, MessageType.Warning);
                return;
            }

            var result = await operation(lookup.Value).WaitAsync(OperationTimeout);
            _report($"{Name}：{result.Message}", result.IsSuccess ? MessageType.Success : MessageType.Warning);
        }
        catch (Exception exception)
        {
            _report($"{Name}：{exception.Message}", MessageType.Error);
        }
        finally
        {
            IsBusy = false;
        }
    }
}

/// <summary>设备扩展信息行。</summary>
public sealed partial class DeviceDetailItemViewModel : ObservableObject
{
    public DeviceDetailItemViewModel(string key, string value)
    {
        Key = key;
        Value = value;
    }

    /// <summary>原始键名；界面通过 "Detail." + 键名 取本地化标签，缺少词条时直接显示键名（如 PLC 地址 D100）。</summary>
    public string Key { get; }

    /// <summary>当前取值（只读文本）。</summary>
    [ObservableProperty]
    private string value = string.Empty;
}

/// <summary>设备列表构建工具：按注册表顺序生成并原地更新设备卡片。</summary>
internal static class DeviceListBuilder
{
    public static void Synchronize(
        ObservableCollection<DeviceItemViewModel> target,
        IReadOnlyList<DeviceStatus> statuses,
        IDeviceRegistry registry,
        DeviceManager deviceManager,
        IDeviceModePolicy modePolicy,
        Action<string, MessageType> report)
    {
        CollectionSync.Synchronize(
            target,
            statuses,
            status => status.Id,
            item => item.Id,
            status => new DeviceItemViewModel(status, registry, deviceManager, modePolicy, report),
            (item, status) => item.Apply(status));
    }
}
