using System.Windows;
using System.Windows.Controls;

namespace AutomationFramework.Controls.Controls;

/// <summary>工艺参数仪表控件：标题 + 当前值/单位 + 进度条 + 目标刻度线。</summary>
public sealed class ProcessGauge : Control
{
    static ProcessGauge()
    {
        DefaultStyleKeyProperty.OverrideMetadata(
            typeof(ProcessGauge),
            new FrameworkPropertyMetadata(typeof(ProcessGauge)));
    }

    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(
        nameof(Title), typeof(string), typeof(ProcessGauge), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty ValueProperty = DependencyProperty.Register(
        nameof(Value), typeof(double), typeof(ProcessGauge), new PropertyMetadata(0d));

    public static readonly DependencyProperty MinimumProperty = DependencyProperty.Register(
        nameof(Minimum), typeof(double), typeof(ProcessGauge), new PropertyMetadata(0d));

    public static readonly DependencyProperty MaximumProperty = DependencyProperty.Register(
        nameof(Maximum), typeof(double), typeof(ProcessGauge), new PropertyMetadata(100d));

    public static readonly DependencyProperty TargetProperty = DependencyProperty.Register(
        nameof(Target), typeof(double), typeof(ProcessGauge), new PropertyMetadata(0d));

    public static readonly DependencyProperty UnitProperty = DependencyProperty.Register(
        nameof(Unit), typeof(string), typeof(ProcessGauge), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty DecimalsProperty = DependencyProperty.Register(
        nameof(Decimals), typeof(int), typeof(ProcessGauge), new PropertyMetadata(2));

    public static readonly DependencyProperty AccentBrushProperty = DependencyProperty.Register(
        nameof(AccentBrush), typeof(System.Windows.Media.Brush), typeof(ProcessGauge), new PropertyMetadata(null));

    public static readonly DependencyProperty ShowTargetProperty = DependencyProperty.Register(
        nameof(ShowTarget), typeof(bool), typeof(ProcessGauge), new PropertyMetadata(true));

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public double Value
    {
        get => (double)GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    public double Minimum
    {
        get => (double)GetValue(MinimumProperty);
        set => SetValue(MinimumProperty, value);
    }

    public double Maximum
    {
        get => (double)GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    public double Target
    {
        get => (double)GetValue(TargetProperty);
        set => SetValue(TargetProperty, value);
    }

    public string Unit
    {
        get => (string)GetValue(UnitProperty);
        set => SetValue(UnitProperty, value);
    }

    public int Decimals
    {
        get => (int)GetValue(DecimalsProperty);
        set => SetValue(DecimalsProperty, value);
    }

    public System.Windows.Media.Brush? AccentBrush
    {
        get => (System.Windows.Media.Brush?)GetValue(AccentBrushProperty);
        set => SetValue(AccentBrushProperty, value);
    }

    public bool ShowTarget
    {
        get => (bool)GetValue(ShowTargetProperty);
        set => SetValue(ShowTargetProperty, value);
    }
}
