using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace AutomationFramework.Controls.Controls;

/// <summary>轴点动操作控件</summary>
public sealed class JogPanel : Control
{
    static JogPanel()
    {
        DefaultStyleKeyProperty.OverrideMetadata(
            typeof(JogPanel),
            new FrameworkPropertyMetadata(typeof(JogPanel)));
    }

    public static readonly DependencyProperty AxisNameProperty = DependencyProperty.Register(
        nameof(AxisName), typeof(string), typeof(JogPanel), new PropertyMetadata("Axis"));

    public static readonly DependencyProperty PositionProperty = DependencyProperty.Register(
        nameof(Position), typeof(double), typeof(JogPanel), new PropertyMetadata(0d));

    public static readonly DependencyProperty JogPositiveCommandProperty = DependencyProperty.Register(
        nameof(JogPositiveCommand), typeof(ICommand), typeof(JogPanel), new PropertyMetadata(null));

    public static readonly DependencyProperty JogNegativeCommandProperty = DependencyProperty.Register(
        nameof(JogNegativeCommand), typeof(ICommand), typeof(JogPanel), new PropertyMetadata(null));

    public static readonly DependencyProperty HomeCommandProperty = DependencyProperty.Register(
        nameof(HomeCommand), typeof(ICommand), typeof(JogPanel), new PropertyMetadata(null));

    public static readonly DependencyProperty StopCommandProperty = DependencyProperty.Register(
        nameof(StopCommand), typeof(ICommand), typeof(JogPanel), new PropertyMetadata(null));

    public string AxisName
    {
        get => (string)GetValue(AxisNameProperty);
        set => SetValue(AxisNameProperty, value);
    }

    public double Position
    {
        get => (double)GetValue(PositionProperty);
        set => SetValue(PositionProperty, value);
    }

    public ICommand? JogPositiveCommand
    {
        get => (ICommand?)GetValue(JogPositiveCommandProperty);
        set => SetValue(JogPositiveCommandProperty, value);
    }

    public ICommand? JogNegativeCommand
    {
        get => (ICommand?)GetValue(JogNegativeCommandProperty);
        set => SetValue(JogNegativeCommandProperty, value);
    }

    public ICommand? HomeCommand
    {
        get => (ICommand?)GetValue(HomeCommandProperty);
        set => SetValue(HomeCommandProperty, value);
    }

    public ICommand? StopCommand
    {
        get => (ICommand?)GetValue(StopCommandProperty);
        set => SetValue(StopCommandProperty, value);
    }
}
