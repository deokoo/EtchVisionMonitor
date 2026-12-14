using System.Windows;
using System.Windows.Controls;
using AutomationFramework.Core.Models;

namespace AutomationFramework.Controls.Controls;

/// <summary>轴位置与速度显示控件：大号位置读数 + 速度 + 使能/回零/运动/报警状态标记。</summary>
public sealed class AxisPositionPanel : Control
{
    static AxisPositionPanel()
    {
        DefaultStyleKeyProperty.OverrideMetadata(
            typeof(AxisPositionPanel),
            new FrameworkPropertyMetadata(typeof(AxisPositionPanel)));
    }

    public static readonly DependencyProperty AxisNameProperty = DependencyProperty.Register(
        nameof(AxisName), typeof(string), typeof(AxisPositionPanel), new PropertyMetadata("Axis"));

    public static readonly DependencyProperty PositionProperty = DependencyProperty.Register(
        nameof(Position), typeof(double), typeof(AxisPositionPanel), new PropertyMetadata(0d));

    public static readonly DependencyProperty VelocityProperty = DependencyProperty.Register(
        nameof(Velocity), typeof(double), typeof(AxisPositionPanel), new PropertyMetadata(0d));

    public static readonly DependencyProperty UnitProperty = DependencyProperty.Register(
        nameof(Unit), typeof(string), typeof(AxisPositionPanel), new PropertyMetadata("mm"));

    public static readonly DependencyProperty IsMovingProperty = DependencyProperty.Register(
        nameof(IsMoving), typeof(bool), typeof(AxisPositionPanel), new PropertyMetadata(false));

    public static readonly DependencyProperty IsEnabledStateProperty = DependencyProperty.Register(
        nameof(IsEnabledState), typeof(bool), typeof(AxisPositionPanel), new PropertyMetadata(false));

    public static readonly DependencyProperty IsHomedProperty = DependencyProperty.Register(
        nameof(IsHomed), typeof(bool), typeof(AxisPositionPanel), new PropertyMetadata(false));

    public static readonly DependencyProperty IsAlarmProperty = DependencyProperty.Register(
        nameof(IsAlarm), typeof(bool), typeof(AxisPositionPanel), new PropertyMetadata(false));

    public static readonly DependencyProperty ErrorCodeProperty = DependencyProperty.Register(
        nameof(ErrorCode), typeof(string), typeof(AxisPositionPanel), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty AxisStatusProperty = DependencyProperty.Register(
        nameof(AxisStatus), typeof(AxisStatus), typeof(AxisPositionPanel),
        new PropertyMetadata(null, OnAxisStatusChanged));

    public string AxisName
    {
        get => (string)GetValue(AxisNameProperty);
        set => SetValue(AxisNameProperty, value);
    }

    public double Position
    {
        get => (double)GetValue(PositionProperty);
        set => SetValue(PositionProperty, value);
    }

    public double Velocity
    {
        get => (double)GetValue(VelocityProperty);
        set => SetValue(VelocityProperty, value);
    }

    public string Unit
    {
        get => (string)GetValue(UnitProperty);
        set => SetValue(UnitProperty, value);
    }

    public bool IsMoving
    {
        get => (bool)GetValue(IsMovingProperty);
        set => SetValue(IsMovingProperty, value);
    }

    public bool IsEnabledState
    {
        get => (bool)GetValue(IsEnabledStateProperty);
        set => SetValue(IsEnabledStateProperty, value);
    }

    public bool IsHomed
    {
        get => (bool)GetValue(IsHomedProperty);
        set => SetValue(IsHomedProperty, value);
    }

    public bool IsAlarm
    {
        get => (bool)GetValue(IsAlarmProperty);
        set => SetValue(IsAlarmProperty, value);
    }

    public string ErrorCode
    {
        get => (string)GetValue(ErrorCodeProperty);
        set => SetValue(ErrorCodeProperty, value);
    }

    public AxisStatus? AxisStatus
    {
        get => (AxisStatus?)GetValue(AxisStatusProperty);
        set => SetValue(AxisStatusProperty, value);
    }

    private static void OnAxisStatusChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        if (sender is not AxisPositionPanel panel || args.NewValue is not AxisStatus status)
        {
            return;
        }

        panel.AxisName = status.Name;
        panel.Position = status.Position;
        panel.Velocity = status.Velocity;
        panel.IsMoving = status.IsMoving;
        panel.IsEnabledState = status.IsEnabled;
        panel.IsHomed = status.IsHomed;
        panel.IsAlarm = status.IsAlarm;
        panel.ErrorCode = status.ErrorCode ?? string.Empty;
    }
}
