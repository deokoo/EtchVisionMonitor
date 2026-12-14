using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using AutomationFramework.Core.Enums;

namespace AutomationFramework.Controls.Controls;

/// <summary>中英文切换控件</summary>
public sealed class LanguageSwitcher : Control
{
    static LanguageSwitcher()
    {
        DefaultStyleKeyProperty.OverrideMetadata(
            typeof(LanguageSwitcher),
            new FrameworkPropertyMetadata(typeof(LanguageSwitcher)));
    }

    public static readonly DependencyProperty LanguagesProperty = DependencyProperty.Register(
        nameof(Languages), typeof(IEnumerable<AppLanguage>), typeof(LanguageSwitcher),
        new PropertyMetadata(Enum.GetValues<AppLanguage>()));

    public static readonly DependencyProperty SelectedLanguageProperty = DependencyProperty.Register(
        nameof(SelectedLanguage), typeof(AppLanguage), typeof(LanguageSwitcher),
        new FrameworkPropertyMetadata(AppLanguage.Chinese, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnSelectionChanged));

    public static readonly DependencyProperty SelectionChangedCommandProperty = DependencyProperty.Register(
        nameof(SelectionChangedCommand), typeof(ICommand), typeof(LanguageSwitcher), new PropertyMetadata(null));

    public IEnumerable<AppLanguage> Languages
    {
        get => (IEnumerable<AppLanguage>)GetValue(LanguagesProperty);
        set => SetValue(LanguagesProperty, value);
    }

    public AppLanguage SelectedLanguage
    {
        get => (AppLanguage)GetValue(SelectedLanguageProperty);
        set => SetValue(SelectedLanguageProperty, value);
    }

    public ICommand? SelectionChangedCommand
    {
        get => (ICommand?)GetValue(SelectionChangedCommandProperty);
        set => SetValue(SelectionChangedCommandProperty, value);
    }

    private static void OnSelectionChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        if (sender is LanguageSwitcher switcher)
        {
            switcher.SelectionChangedCommand?.Execute(args.NewValue);
        }
    }
}
