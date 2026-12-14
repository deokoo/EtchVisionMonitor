using System.Windows;
using System.Windows.Controls;

namespace AutomationFramework.Controls.Controls;

/// <summary>可折叠分区卡片控件</summary>
public sealed class SectionCard : ContentControl
{
    static SectionCard()
    {
        DefaultStyleKeyProperty.OverrideMetadata(
            typeof(SectionCard),
            new FrameworkPropertyMetadata(typeof(SectionCard)));
    }

    public static readonly DependencyProperty HeaderProperty = DependencyProperty.Register(
        nameof(Header), typeof(string), typeof(SectionCard), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty IsExpandedProperty = DependencyProperty.Register(
        nameof(IsExpanded), typeof(bool), typeof(SectionCard),
        new FrameworkPropertyMetadata(true, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

    public string Header
    {
        get => (string)GetValue(HeaderProperty);
        set => SetValue(HeaderProperty, value);
    }

    public bool IsExpanded
    {
        get => (bool)GetValue(IsExpandedProperty);
        set => SetValue(IsExpandedProperty, value);
    }
}
