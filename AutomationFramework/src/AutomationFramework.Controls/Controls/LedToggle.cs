using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;

namespace AutomationFramework.Controls.Controls;

/// <summary>
/// LED 风格开关控件。点击时翻转 <see cref="IsOn"/> 并执行 <see cref="ToggleCommand"/>（参数为新状态）；
/// <see cref="IsInteractive"/> 为 false 时仅作指示灯使用。
/// </summary>
public sealed class LedToggle : Button
{
    static LedToggle()
    {
        DefaultStyleKeyProperty.OverrideMetadata(
            typeof(LedToggle),
            new FrameworkPropertyMetadata(typeof(LedToggle)));

        FocusableProperty.OverrideMetadata(typeof(LedToggle), new FrameworkPropertyMetadata(false));
    }

    public static readonly DependencyProperty IsOnProperty = DependencyProperty.Register(
        nameof(IsOn), typeof(bool), typeof(LedToggle),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault));

    public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(
        nameof(Label), typeof(string), typeof(LedToggle), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty DescriptionProperty = DependencyProperty.Register(
        nameof(Description), typeof(string), typeof(LedToggle), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty IsInteractiveProperty = DependencyProperty.Register(
        nameof(IsInteractive), typeof(bool), typeof(LedToggle), new PropertyMetadata(true));

    public static readonly DependencyProperty ToggleCommandProperty = DependencyProperty.Register(
        nameof(ToggleCommand), typeof(ICommand), typeof(LedToggle), new PropertyMetadata(null));

    public static readonly DependencyProperty ToggleCommandParameterProperty = DependencyProperty.Register(
        nameof(ToggleCommandParameter), typeof(object), typeof(LedToggle), new PropertyMetadata(null));

    public object? ToggleCommandParameter
    {
        get => GetValue(ToggleCommandParameterProperty);
        set => SetValue(ToggleCommandParameterProperty, value);
    }

    public bool IsOn
    {
        get => (bool)GetValue(IsOnProperty);
        set => SetValue(IsOnProperty, value);
    }

    public string Label
    {
        get => (string)GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    public string Description
    {
        get => (string)GetValue(DescriptionProperty);
        set => SetValue(DescriptionProperty, value);
    }

    public bool IsInteractive
    {
        get => (bool)GetValue(IsInteractiveProperty);
        set => SetValue(IsInteractiveProperty, value);
    }

    public ICommand? ToggleCommand
    {
        get => (ICommand?)GetValue(ToggleCommandProperty);
        set => SetValue(ToggleCommandProperty, value);
    }

    protected override void OnClick()
    {
        if (IsInteractive)
        {
            BindingAware.SetValue(this, IsOnProperty, !IsOn);
            ToggleCommand?.Execute(ToggleCommandParameter ?? IsOn);
        }

        base.OnClick();
    }
}

/// <summary>在保留绑定表达式的前提下更新依赖属性的值。</summary>
internal static class BindingAware
{
    /// <summary>TwoWay / OneWayToSource 绑定时回写数据源；OneWay 或未绑定时仅设置当前值。</summary>
    public static void SetValue(DependencyObject target, DependencyProperty property, object value)
    {
        var binding = BindingOperations.GetBinding(target, property);
        if (binding is not null &&
            (binding.Mode == BindingMode.TwoWay || binding.Mode == BindingMode.OneWayToSource))
        {
            target.SetValue(property, value);
            return;
        }

        target.SetCurrentValue(property, value);
    }
}
