using System.Windows;
using System.Windows.Controls;

namespace AutomationFramework.Controls.Controls;

/// <summary>页面标题区控件：标题 + 副说明。</summary>
public sealed class PageHeader : Control
{
    static PageHeader()
    {
        DefaultStyleKeyProperty.OverrideMetadata(
            typeof(PageHeader),
            new FrameworkPropertyMetadata(typeof(PageHeader)));
    }

    public static readonly DependencyProperty TitleProperty = DependencyProperty.Register(
        nameof(Title), typeof(string), typeof(PageHeader), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty SubtitleProperty = DependencyProperty.Register(
        nameof(Subtitle), typeof(string), typeof(PageHeader), new PropertyMetadata(string.Empty));

    public string Title
    {
        get => (string)GetValue(TitleProperty);
        set => SetValue(TitleProperty, value);
    }

    public string Subtitle
    {
        get => (string)GetValue(SubtitleProperty);
        set => SetValue(SubtitleProperty, value);
    }
}
