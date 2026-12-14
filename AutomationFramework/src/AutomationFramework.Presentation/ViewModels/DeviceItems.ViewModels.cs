using AutomationFramework.Controls.Localization;
using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AutomationFramework.Presentation.ViewModels;

/// <summary>运动轴条目：承载单轴实时位置与状态。</summary>
public sealed partial class AxisItemViewModel : ObservableObject
{
    [ObservableProperty]
    private int index;

    [ObservableProperty]
    private string name = string.Empty;

    [ObservableProperty]
    private string unit = "mm";

    [ObservableProperty]
    private double position;

    [ObservableProperty]
    private double velocity;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEnabledText))]
    private bool isEnabled;

    [ObservableProperty]
    private bool isMoving;

    [ObservableProperty]
    private bool isHomed;

    [ObservableProperty]
    private bool isAlarm;

    [ObservableProperty]
    private string errorCode = string.Empty;

    public string IsEnabledText => Loc.Instance["AxisEnabled." + (IsEnabled ? "True" : "False")];

    public void Update(AxisStatus status)
    {
        Index = status.Index;
        Name = status.Name;
        Position = status.Position;
        Velocity = status.Velocity;
        IsEnabled = status.IsEnabled;
        IsMoving = status.IsMoving;
        IsHomed = status.IsHomed;
        IsAlarm = status.IsAlarm;
        ErrorCode = status.ErrorCode ?? string.Empty;
    }
}

/// <summary>IO 点条目：数字量以 LED 开关呈现，可写的数字输出支持点击切换。</summary>
public sealed partial class IoPointItemViewModel : ObservableObject
{
    private static readonly TimeSpan OperationTimeout = TimeSpan.FromSeconds(5);

    private readonly Func<IIoModule?> _resolveModule;

    public IoPointItemViewModel(IoPoint point, Func<IIoModule?> resolveModule)
    {
        _resolveModule = resolveModule;
        Id = point.Id;
        Name = point.Name ?? point.Id;
        Address = point.Address;
        Type = point.Type;
        Unit = point.Unit ?? string.Empty;
    }

    [ObservableProperty]
    private string id = string.Empty;

    [ObservableProperty]
    private string name = string.Empty;

    [ObservableProperty]
    private string address = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(TypeText), nameof(IsDigital), nameof(IsWritable), nameof(ValueText))]
    private IoPointType type;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ValueText))]
    private bool isOn;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ValueText))]
    private double analogValue;

    [ObservableProperty]
    private string unit = string.Empty;

    [ObservableProperty]
    private bool isGood = true;

    public bool IsDigital => Type is IoPointType.DigitalInput or IoPointType.DigitalOutput;

    public bool IsWritable => Type == IoPointType.DigitalOutput;

    public string TypeText => Loc.Instance.EnumText("IoPointType.", Type);

    public string ValueText => IsDigital ? (IsOn ? "ON" : "OFF") : $"{AnalogValue:F2} {Unit}".TrimEnd();

    public string OutputText => Loc.Instance["Io.Output"];

    public void Update(IoValue value)
    {
        if (value.Value is bool flag)
        {
            IsOn = flag;
        }
        else if (value.Value is not null && double.TryParse(value.Value.ToString(), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var number))
        {
            AnalogValue = number;
        }

        IsGood = value.QualityGood;
    }

    [RelayCommand]
    private async Task ToggleAsync(bool? next)
    {
        if (next is null || _resolveModule() is not { } module)
        {
            return;
        }

        var result = await module.WriteDigitalAsync(Address, next.Value).WaitAsync(OperationTimeout);
        if (result.IsSuccess)
        {
            IsOn = next.Value;
        }
    }
}

/// <summary>E84 信号条目。</summary>
public sealed partial class E84SignalItemViewModel : ObservableObject
{
    public E84SignalItemViewModel(string name, bool isOutput, string descriptionKey)
    {
        Name = name;
        IsOutput = isOutput;
        DescriptionKey = descriptionKey;
    }

    public string Name { get; }

    public bool IsOutput { get; }

    public string DescriptionKey { get; }

    public string LabelText => Loc.Instance["E84.Signal." + Name];

    public string DirectionText => Loc.Instance[IsOutput ? "E84.Output" : "E84.Input"];

    [ObservableProperty]
    private bool isOn;
}

/// <summary>SECS/GEM 消息日志条目。</summary>
public sealed partial class SecsLogItemViewModel : ObservableObject
{
    [ObservableProperty]
    private string timeText = string.Empty;

    [ObservableProperty]
    private string directionText = string.Empty;

    [ObservableProperty]
    private string streamFunction = string.Empty;

    [ObservableProperty]
    private string bodyText = string.Empty;

    [ObservableProperty]
    private bool isReceived;

    public string Title => $"S{StreamFunction}";
}

/// <summary>趋势曲线可选标签。</summary>
public sealed class TrendTagItemViewModel
{
    public TrendTagItemViewModel(string key, string subsystemName)
    {
        Key = key;
        LabelText = $"{subsystemName} · {key}";
    }

    public string Key { get; }

    public string LabelText { get; }

    public override string ToString() => LabelText;
}
