using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AutomationFramework.Core.Models;

namespace AutomationFramework.Controls.Controls;

/// <summary>顶部报警条控件：<see cref="Alarm"/> 为首要报警，<see cref="Alarms"/> 用于显示活动报警数量。</summary>
public sealed class AlarmBanner : Control
{
    static AlarmBanner()
    {
        DefaultStyleKeyProperty.OverrideMetadata(
            typeof(AlarmBanner),
            new FrameworkPropertyMetadata(typeof(AlarmBanner)));
    }

    public static readonly DependencyProperty AlarmProperty = DependencyProperty.Register(
        nameof(Alarm), typeof(AlarmEvent), typeof(AlarmBanner), new PropertyMetadata(null));

    public static readonly DependencyProperty AlarmsProperty = DependencyProperty.Register(
        nameof(Alarms), typeof(System.Collections.IEnumerable), typeof(AlarmBanner), new PropertyMetadata(null));

    public static readonly DependencyProperty AcknowledgeCommandProperty = DependencyProperty.Register(
        nameof(AcknowledgeCommand), typeof(ICommand), typeof(AlarmBanner), new PropertyMetadata(null));

    public static readonly DependencyProperty ClearCommandProperty = DependencyProperty.Register(
        nameof(ClearCommand), typeof(ICommand), typeof(AlarmBanner), new PropertyMetadata(null));

    public static readonly DependencyProperty SummaryTextProperty = DependencyProperty.Register(
        nameof(SummaryText), typeof(string), typeof(AlarmBanner), new PropertyMetadata(string.Empty));

    public AlarmEvent? Alarm
    {
        get => (AlarmEvent?)GetValue(AlarmProperty);
        set => SetValue(AlarmProperty, value);
    }

    public System.Collections.IEnumerable? Alarms
    {
        get => (System.Collections.IEnumerable?)GetValue(AlarmsProperty);
        set => SetValue(AlarmsProperty, value);
    }

    public ICommand? AcknowledgeCommand
    {
        get => (ICommand?)GetValue(AcknowledgeCommandProperty);
        set => SetValue(AcknowledgeCommandProperty, value);
    }

    public ICommand? ClearCommand
    {
        get => (ICommand?)GetValue(ClearCommandProperty);
        set => SetValue(ClearCommandProperty, value);
    }

    /// <summary>摘要文字（例如“活动报警 3 条”），由视图模型按当前语言生成。</summary>
    public string SummaryText
    {
        get => (string)GetValue(SummaryTextProperty);
        set => SetValue(SummaryTextProperty, value);
    }
}
