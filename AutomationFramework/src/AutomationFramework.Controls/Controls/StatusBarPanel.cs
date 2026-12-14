using System.Windows;
using System.Windows.Controls;
using AutomationFramework.Core.Enums;

namespace AutomationFramework.Controls.Controls;

/// <summary>底部状态栏控件：状态文字、连接状态、运行模式、主题、语言、用户与时钟。</summary>
public sealed class StatusBarPanel : Control
{
    static StatusBarPanel()
    {
        DefaultStyleKeyProperty.OverrideMetadata(
            typeof(StatusBarPanel),
            new FrameworkPropertyMetadata(typeof(StatusBarPanel)));
    }

    public static readonly DependencyProperty StatusTextProperty = DependencyProperty.Register(
        nameof(StatusText), typeof(string), typeof(StatusBarPanel), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty ConnectionStateProperty = DependencyProperty.Register(
        nameof(ConnectionState), typeof(DeviceConnectionState), typeof(StatusBarPanel),
        new PropertyMetadata(DeviceConnectionState.NotInitialized));

    public static readonly DependencyProperty ModeProperty = DependencyProperty.Register(
        nameof(Mode), typeof(DeviceMode), typeof(StatusBarPanel),
        new PropertyMetadata(DeviceMode.Simulation));

    public static readonly DependencyProperty ThemeProperty = DependencyProperty.Register(
        nameof(Theme), typeof(AppTheme), typeof(StatusBarPanel),
        new PropertyMetadata(AppTheme.IndustrialBlue));

    public static readonly DependencyProperty UiLanguageProperty = DependencyProperty.Register(
        nameof(UiLanguage), typeof(AppLanguage), typeof(StatusBarPanel),
        new PropertyMetadata(AppLanguage.Chinese));

    public static readonly DependencyProperty UserNameProperty = DependencyProperty.Register(
        nameof(UserName), typeof(string), typeof(StatusBarPanel), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty ClockTextProperty = DependencyProperty.Register(
        nameof(ClockText), typeof(string), typeof(StatusBarPanel), new PropertyMetadata(string.Empty));

    public string StatusText
    {
        get => (string)GetValue(StatusTextProperty);
        set => SetValue(StatusTextProperty, value);
    }

    public DeviceConnectionState ConnectionState
    {
        get => (DeviceConnectionState)GetValue(ConnectionStateProperty);
        set => SetValue(ConnectionStateProperty, value);
    }

    public DeviceMode Mode
    {
        get => (DeviceMode)GetValue(ModeProperty);
        set => SetValue(ModeProperty, value);
    }

    public AppTheme Theme
    {
        get => (AppTheme)GetValue(ThemeProperty);
        set => SetValue(ThemeProperty, value);
    }

    public AppLanguage UiLanguage
    {
        get => (AppLanguage)GetValue(UiLanguageProperty);
        set => SetValue(UiLanguageProperty, value);
    }

    public string UserName
    {
        get => (string)GetValue(UserNameProperty);
        set => SetValue(UserNameProperty, value);
    }

    public string ClockText
    {
        get => (string)GetValue(ClockTextProperty);
        set => SetValue(ClockTextProperty, value);
    }
}
