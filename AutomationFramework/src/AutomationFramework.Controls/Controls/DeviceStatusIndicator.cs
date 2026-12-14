using System.Windows;
using System.Windows.Controls;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;

namespace AutomationFramework.Controls.Controls;

/// <summary>设备状态指示控件：连接指示灯 + 名称 + 运行状态 + 模式徽标，全部由依赖属性驱动。</summary>
public sealed class DeviceStatusIndicator : Control
{
    static DeviceStatusIndicator()
    {
        DefaultStyleKeyProperty.OverrideMetadata(
            typeof(DeviceStatusIndicator),
            new FrameworkPropertyMetadata(typeof(DeviceStatusIndicator)));
    }

    public static readonly DependencyProperty LabelProperty = DependencyProperty.Register(
        nameof(Label), typeof(string), typeof(DeviceStatusIndicator), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty StateProperty = DependencyProperty.Register(
        nameof(State), typeof(DeviceState), typeof(DeviceStatusIndicator),
        new PropertyMetadata(DeviceState.Unknown));

    public static readonly DependencyProperty ConnectionStateProperty = DependencyProperty.Register(
        nameof(ConnectionState), typeof(DeviceConnectionState), typeof(DeviceStatusIndicator),
        new PropertyMetadata(DeviceConnectionState.NotInitialized));

    public static readonly DependencyProperty ModeProperty = DependencyProperty.Register(
        nameof(Mode), typeof(DeviceMode), typeof(DeviceStatusIndicator),
        new PropertyMetadata(DeviceMode.Simulation));

    public static readonly DependencyProperty IsHealthyProperty = DependencyProperty.Register(
        nameof(IsHealthy), typeof(bool), typeof(DeviceStatusIndicator), new PropertyMetadata(true));

    public static readonly DependencyProperty CategoryProperty = DependencyProperty.Register(
        nameof(Category), typeof(DeviceCategory), typeof(DeviceStatusIndicator),
        new PropertyMetadata(DeviceCategory.Generic));

    public static readonly DependencyProperty DetailTextProperty = DependencyProperty.Register(
        nameof(DetailText), typeof(string), typeof(DeviceStatusIndicator), new PropertyMetadata(string.Empty));

    public static readonly DependencyProperty StatusProperty = DependencyProperty.Register(
        nameof(Status), typeof(DeviceStatus), typeof(DeviceStatusIndicator),
        new PropertyMetadata(null, OnStatusChanged));

    public string Label
    {
        get => (string)GetValue(LabelProperty);
        set => SetValue(LabelProperty, value);
    }

    public DeviceState State
    {
        get => (DeviceState)GetValue(StateProperty);
        set => SetValue(StateProperty, value);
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

    public bool IsHealthy
    {
        get => (bool)GetValue(IsHealthyProperty);
        set => SetValue(IsHealthyProperty, value);
    }

    public DeviceCategory Category
    {
        get => (DeviceCategory)GetValue(CategoryProperty);
        set => SetValue(CategoryProperty, value);
    }

    public string DetailText
    {
        get => (string)GetValue(DetailTextProperty);
        set => SetValue(DetailTextProperty, value);
    }

    public DeviceStatus? Status
    {
        get => (DeviceStatus?)GetValue(StatusProperty);
        set => SetValue(StatusProperty, value);
    }

    private static void OnStatusChanged(DependencyObject sender, DependencyPropertyChangedEventArgs args)
    {
        if (sender is not DeviceStatusIndicator indicator)
        {
            return;
        }

        if (args.NewValue is not DeviceStatus status)
        {
            return;
        }

        indicator.Label = status.Name;
        indicator.State = status.State;
        indicator.ConnectionState = status.ConnectionState;
        indicator.Mode = status.Mode;
        indicator.IsHealthy = status.IsHealthy;
        indicator.DetailText = status.Message;
    }
}
