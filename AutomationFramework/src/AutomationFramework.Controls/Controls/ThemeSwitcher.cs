using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AutomationFramework.Core.Enums;

namespace AutomationFramework.Controls.Controls;

/// <summary>主题切换控件</summary>
public sealed class ThemeSwitcher : Control
{
    static ThemeSwitcher()
    {
        DefaultStyleKeyProperty.OverrideMetadata(
            typeof(ThemeSwitcher),
            new FrameworkPropertyMetadata(typeof(ThemeSwitcher)));
    }

    public static readonly DependencyProperty ThemesProperty = DependencyProperty.Register(
        nameof(Themes), typeof(IEnumerable<AppTheme>), typeof(ThemeSwitcher),
        new PropertyMetadata(Enum.GetValues<AppTheme>()));

    public static readonly DependencyProperty SelectedThemeProperty = DependencyProperty.Register(
        nameof(SelectedTheme), typeof(AppTheme), typeof(ThemeSwitcher),
        new FrameworkPropertyMetadata(AppTheme.IndustrialBlue, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnSelectionChanged));

    public static readonly DependencyProperty SelectionChangedCommandProperty = DependencyProperty.Register(
        nameof(SelectionChangedCommand), typeof(ICommand), typeof(ThemeSwitcher), new PropertyMetadata(null));

    public IEnumerable<AppTheme> Themes
    {
        get => (IEnumerable<AppTheme>)GetValue(ThemesProperty);
        set => SetValue(ThemesProperty, value);
    }

    public AppTheme SelectedTheme
    {
        get => (AppTheme)GetValue(SelectedThemeProperty);
        set => SetValue(SelectedThemeProperty, value);
    }

    public ICommand? SelectionChangedCommand
    {
        get => (ICommand?)GetValue(SelectionChangedCommandProperty);
        set => SetValue(SelectionChangedCommandProperty, value);
    }

    private static void OnSelectionChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        if (sender is ThemeSwitcher switcher)
        {
            switcher.SelectionChangedCommand?.Execute(args.NewValue);
        }
    }
}
