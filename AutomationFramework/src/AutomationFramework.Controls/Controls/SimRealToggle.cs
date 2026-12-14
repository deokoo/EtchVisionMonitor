using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AutomationFramework.Core.Enums;

namespace AutomationFramework.Controls.Controls;

/// <summary>
/// 模拟/真实模式切换控件。点击时在 Simulation 与 Real 之间翻转并执行 <see cref="ModeChangedCommand"/>（参数为新模式）。
/// </summary>
public sealed class SimRealToggle : Button
{
    static SimRealToggle()
    {
        DefaultStyleKeyProperty.OverrideMetadata(
            typeof(SimRealToggle),
            new FrameworkPropertyMetadata(typeof(SimRealToggle)));

        FocusableProperty.OverrideMetadata(typeof(SimRealToggle), new FrameworkPropertyMetadata(false));
    }

    public static readonly DependencyProperty ModeProperty = DependencyProperty.Register(
        nameof(Mode), typeof(DeviceMode), typeof(SimRealToggle),
        new FrameworkPropertyMetadata(DeviceMode.Simulation));

    public static readonly DependencyProperty ModeChangedCommandProperty = DependencyProperty.Register(
        nameof(ModeChangedCommand), typeof(ICommand), typeof(SimRealToggle), new PropertyMetadata(null));

    public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(
        nameof(Label), typeof(string), typeof(SimRealToggle), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty SimulationLabelProperty = DependencyProperty.Register(
        nameof(SimulationLabel), typeof(string), typeof(SimRealToggle), new PropertyMetadata("SIM"));

    public static readonly DependencyProperty RealLabelProperty = DependencyProperty.Register(
        nameof(RealLabel), typeof(string), typeof(SimRealToggle), new PropertyMetadata("REAL"));

    public static readonly DependencyProperty IsInteractiveProperty = DependencyProperty.Register(
        nameof(IsInteractive), typeof(bool), typeof(SimRealToggle), new PropertyMetadata(true));

    public DeviceMode Mode
    {
        get => (DeviceMode)GetValue(ModeProperty);
        set => SetValue(ModeProperty, value);
    }

    public ICommand? ModeChangedCommand
    {
        get => (ICommand?)GetValue(ModeChangedCommandProperty);
        set => SetValue(ModeChangedCommandProperty, value);
    }

    public string Label
    {
        get => (string)GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    public string SimulationLabel
    {
        get => (string)GetValue(SimulationLabelProperty);
        set => SetValue(SimulationLabelProperty, value);
    }

    public string RealLabel
    {
        get => (string)GetValue(RealLabelProperty);
        set => SetValue(RealLabelProperty, value);
    }

    public bool IsInteractive
    {
        get => (bool)GetValue(IsInteractiveProperty);
        set => SetValue(IsInteractiveProperty, value);
    }

    protected override void OnClick()
    {
        if (IsInteractive)
        {
            var next = Mode == DeviceMode.Simulation ? DeviceMode.Real : DeviceMode.Simulation;

            BindingAware.SetValue(this, ModeProperty, next);
            ModeChangedCommand?.Execute(Mode);
        }

        base.OnClick();
    }
}
