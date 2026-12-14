using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace AutomationFramework.Controls.Controls;

/// <summary>
/// IO 点监控控件。条目需暴露 <c>Id</c>、<c>Address</c>、<c>ValueText</c>、<c>TypeText</c>、
/// <c>IsDigital</c>、<c>IsWritable</c>、<c>IsOn</c>、<c>IsGood</c>、<c>ToggleCommand</c>。
/// 可写的数字量以 <see cref="LedToggle"/> 呈现，可直接点击切换输出。
/// </summary>
public sealed class IoMonitor : Control
{
    static IoMonitor()
    {
        DefaultStyleKeyProperty.OverrideMetadata(
            typeof(IoMonitor),
            new FrameworkPropertyMetadata(typeof(IoMonitor)));
    }

    public static readonly DependencyProperty ItemsSourceProperty = DependencyProperty.Register(
        nameof(ItemsSource), typeof(System.Collections.IEnumerable), typeof(IoMonitor), new PropertyMetadata(null));

    public static readonly DependencyProperty SelectedItemProperty = DependencyProperty.Register(
        nameof(SelectedItem), typeof(object), typeof(IoMonitor),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

    public static readonly DependencyProperty RefreshCommandProperty = DependencyProperty.Register(
        nameof(RefreshCommand), typeof(ICommand), typeof(IoMonitor), new PropertyMetadata(null));

    public static readonly DependencyProperty EmptyTextProperty = DependencyProperty.Register(
        nameof(EmptyText), typeof(string), typeof(IoMonitor), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty ColumnsProperty = DependencyProperty.Register(
        nameof(Columns), typeof(int), typeof(IoMonitor), new PropertyMetadata(4));

    public int Columns
    {
        get => (int)GetValue(ColumnsProperty);
        set => SetValue(ColumnsProperty, value);
    }

    public System.Collections.IEnumerable? ItemsSource
    {
        get => (System.Collections.IEnumerable?)GetValue(ItemsSourceProperty);
        set => SetValue(ItemsSourceProperty, value);
    }

    public object? SelectedItem
    {
        get => GetValue(SelectedItemProperty);
        set => SetValue(SelectedItemProperty, value);
    }

    public ICommand? RefreshCommand
    {
        get => (ICommand?)GetValue(RefreshCommandProperty);
        set => SetValue(RefreshCommandProperty, value);
    }

    public string EmptyText
    {
        get => (string)GetValue(EmptyTextProperty);
        set => SetValue(EmptyTextProperty, value);
    }
}
