using System.Collections.ObjectModel;
using AutomationFramework.Controls.Localization;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AutomationFramework.Presentation.Models;

/// <summary>工艺参数条目：设定值可编辑，回读值驱动仪表，同时作为 <c>ProcessGauge</c> 的数据源。</summary>
public sealed partial class ProcessGaugeData : ObservableObject
{
    [ObservableProperty]
    private string title = string.Empty;

    /// <summary>参数名（写入设备时使用）。</summary>
    [ObservableProperty]
    private string parameterName = string.Empty;

    [ObservableProperty]
    private double value;

    [ObservableProperty]
    private double minimum;

    [ObservableProperty]
    private double maximum = 100;

    [ObservableProperty]
    private double target;

    /// <summary>编辑中的设定值（绑定数值输入框），点击应用后才下发到设备。</summary>
    [ObservableProperty]
    private double pendingTarget;

    [ObservableProperty]
    private string unit = string.Empty;

    [ObservableProperty]
    private bool isSettable;

    public Func<double, Task<Core.Results.Result>>? Apply { get; set; }

    [RelayCommand]
    private async Task ApplyAsync()
    {
        if (Apply is null)
        {
            return;
        }

        var result = await Apply(PendingTarget);
        if (result.IsSuccess)
        {
            Target = PendingTarget;
        }
    }
}

/// <summary>报警条目：包裹不可变的 <see cref="AlarmEvent"/> 并提供显示文本。</summary>
public sealed partial class AlarmItemViewModel : ObservableObject
{
    public AlarmItemViewModel(AlarmEvent alarm)
    {
        Alarm = alarm;
    }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(Id), nameof(Code), nameof(Message), nameof(Level), nameof(IsAcknowledged), nameof(LevelText), nameof(StateText), nameof(SourceText), nameof(TimeText))]
    private AlarmEvent alarm;

    public string Id => Alarm.Id;

    public string Code => Alarm.Code;

    public string Message => Alarm.Message;

    public AlarmLevel Level => Alarm.Level;

    public bool IsAcknowledged => Alarm.State != AlarmState.Active;

    public string LevelText => Loc.Instance.EnumText("AlarmLevel.", Alarm.Level);

    public string StateText => Loc.Instance.EnumText("AlarmState.", Alarm.State);

    public string SourceText => Alarm.Source ?? Alarm.DeviceId ?? "—";

    public string TimeText => Alarm.RaisedAt.ToString("HH:mm:ss");

    public override string ToString() => Message;
}

/// <summary>配方参数编辑条目。</summary>
public sealed partial class RecipeParameterItemViewModel : ObservableObject
{
    public RecipeParameterItemViewModel(string name, string value, string? unit)
    {
        Name = name;
        Value = value;
        Unit = unit ?? string.Empty;
    }

    [ObservableProperty]
    private string name = string.Empty;

    [ObservableProperty]
    private string value = string.Empty;

    [ObservableProperty]
    private string unit = string.Empty;

    public Core.Models.RecipeParameter ToParameter() => new()
    {
        Name = Name,
        Value = Value,
        Unit = Unit
    };
}

/// <summary>配方步骤编辑条目。</summary>
public sealed partial class RecipeStepItemViewModel : ObservableObject
{
    public RecipeStepItemViewModel(int order, string name, string? action)
    {
        Order = order;
        Name = name;
        Action = action ?? string.Empty;
    }

    [ObservableProperty]
    private int order;

    [ObservableProperty]
    private string name = string.Empty;

    [ObservableProperty]
    private string action = string.Empty;

    public Core.Models.RecipeStep ToStep() => new()
    {
        Order = Order,
        Name = Name,
        Action = Action
    };
}

/// <summary>配方编辑模型：把不可变的 <see cref="Recipe"/> 映射为可编辑表单。</summary>
public sealed partial class RecipeEditViewModel : ObservableObject
{
    [ObservableProperty]
    private string id = string.Empty;

    [ObservableProperty]
    private string name = string.Empty;

    [ObservableProperty]
    private string version = string.Empty;

    [ObservableProperty]
    private string statusText = string.Empty;

    [ObservableProperty]
    private bool isExisting;

    public ObservableCollection<RecipeParameterItemViewModel> Parameters { get; } = new();

    public ObservableCollection<RecipeStepItemViewModel> Steps { get; } = new();

    public void Load(Recipe recipe)
    {
        Id = recipe.Id;
        Name = recipe.Name;
        Version = recipe.Version ?? "1.0";
        StatusText = Loc.Instance.EnumText("RecipeStatus.", recipe.Status);
        IsExisting = true;

        Parameters.Clear();
        foreach (var parameter in recipe.Parameters)
        {
            Parameters.Add(new RecipeParameterItemViewModel(parameter.Name, parameter.Value?.ToString() ?? string.Empty, parameter.Unit));
        }

        Steps.Clear();
        foreach (var step in recipe.Steps)
        {
            Steps.Add(new RecipeStepItemViewModel(step.Order, step.Name, step.Action));
        }
    }

    /// <summary>新建配方模板：带示例参数与步骤，保存前可任意修改。</summary>
    public void ResetToTemplate()
    {
        Id = $"RCPT-{DateTimeOffset.Now:yyyyMMdd-HHmmss}";
        Name = Loc.Instance["Recipe.DefaultName"];
        Version = "1.0";
        StatusText = Loc.Instance.EnumText("RecipeStatus.", RecipeStatus.Draft);
        IsExisting = false;

        Parameters.Clear();
        Parameters.Add(new RecipeParameterItemViewModel("ChamberPressure", "1.2", "Pa"));
        Parameters.Add(new RecipeParameterItemViewModel("RfPower", "300", "W"));
        Parameters.Add(new RecipeParameterItemViewModel("GasFlow", "100", "sccm"));

        Steps.Clear();
        Steps.Add(new RecipeStepItemViewModel(1, Loc.Instance["Recipe.Step.Load"], "Load"));
        Steps.Add(new RecipeStepItemViewModel(2, Loc.Instance["Recipe.Step.Pump"], "PumpDown"));
        Steps.Add(new RecipeStepItemViewModel(3, Loc.Instance["Recipe.Step.Process"], "RfProcess"));
        Steps.Add(new RecipeStepItemViewModel(4, Loc.Instance["Recipe.Step.Vent"], "Vent"));
        Steps.Add(new RecipeStepItemViewModel(5, Loc.Instance["Recipe.Step.Unload"], "Unload"));
    }

    public Recipe ToRecipe(RecipeStatus status) => new()
    {
        Id = string.IsNullOrWhiteSpace(Id) ? Guid.NewGuid().ToString("N") : Id.Trim(),
        Name = Name.Trim(),
        Version = Version.Trim(),
        Status = status,
        Parameters = Parameters.Select(item => item.ToParameter()).ToList(),
        Steps = Steps.Select(item => item.ToStep()).ToList(),
        UpdatedAt = DateTimeOffset.Now
    };
}
