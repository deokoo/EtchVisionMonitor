using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ScottPlot.WPF;

namespace AutomationFramework.Controls.Controls;

/// <summary>ScottPlot 图表宿主控件，仅通过 DependencyProperty 接收数据，采用深色工业图表配色。</summary>
public sealed class ChartHost : Control
{
    static ChartHost()
    {
        DefaultStyleKeyProperty.OverrideMetadata(
            typeof(ChartHost),
            new FrameworkPropertyMetadata(typeof(ChartHost)));
    }

    public static readonly DependencyProperty ValuesProperty = DependencyProperty.Register(
        nameof(Values), typeof(IEnumerable<double>), typeof(ChartHost),
        new PropertyMetadata(null, OnValuesChanged));

    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(
        nameof(Title), typeof(string), typeof(ChartHost), new PropertyMetadata(string.Empty));

    private WpfPlot? _plot;
    private ScottPlot.Color _lineColor = ScottPlot.Color.FromHex("#FF4EA1FF");

    public IEnumerable<double>? Values
    {
        get => (IEnumerable<double>?)GetValue(ValuesProperty);
        set => SetValue(ValuesProperty, value);
    }

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        _plot = GetTemplateChild("PART_Plot") as WpfPlot;
        if (_plot is not null)
        {
            ApplyChartStyle();
        }

        UpdatePlot();
    }

    private static void OnValuesChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        if (sender is ChartHost host)
        {
            host.UpdatePlot();
        }
    }

    private void ApplyChartStyle()
    {
        if (_plot is null)
        {
            return;
        }

        var plot = _plot.Plot;
        var surface = ResolveBrush("AppBackgroundBrush", "#FF121A26");
        var dataBackground = ResolveBrush("AppBackgroundBrush", "#FF16202E");
        var axis = ResolveBrush("AppMutedForegroundBrush", "#FF5B6B80");
        var grid = ResolveBrush("AppBorderBrush", "#FF263346");
        var label = ResolveBrush("AppForegroundBrush", "#FF9AA8BB");
        var accent = ResolveBrush("AppAccentBrush", "#FF4EA1FF");

        plot.FigureBackground.Color = surface;
        plot.DataBackground.Color = dataBackground;
        plot.Axes.Color(axis);
        plot.Grid.MajorLineColor = grid;
        plot.Grid.MinorLineColor = grid;
        plot.Axes.Bottom.TickLabelStyle.ForeColor = label;
        plot.Axes.Left.TickLabelStyle.ForeColor = label;
        plot.Legend.BackgroundColor = dataBackground;
        plot.Legend.FontColor = label;
        _lineColor = accent;
    }

    /// <summary>从应用资源取画刷颜色（随主题变化），取不到时使用深色回退值。</summary>
    private ScottPlot.Color ResolveBrush(string key, string fallbackHex)
    {
        var brush = TryFindResource(key) as SolidColorBrush;
        return brush is not null
            ? new ScottPlot.Color(brush.Color.R, brush.Color.G, brush.Color.B, brush.Color.A)
            : ScottPlot.Color.FromHex(fallbackHex);
    }

    private void UpdatePlot()
    {
        if (_plot is null)
        {
            return;
        }

        var plot = _plot.Plot;
        plot.Clear();

        var values = Values?.ToArray() ?? Array.Empty<double>();
        if (values.Length > 0)
        {
            var signal = plot.Add.Signal(values);
            signal.Color = _lineColor;
            signal.LineWidth = 2;
            signal.MarkerSize = 0;
            plot.Axes.AutoScale();
            if (plot.Axes.Bottom.Max <= plot.Axes.Bottom.Min)
            {
                plot.Axes.SetLimitsX(0, Math.Max(1, values.Length));
            }
        }

        _plot.Refresh();
    }
}
