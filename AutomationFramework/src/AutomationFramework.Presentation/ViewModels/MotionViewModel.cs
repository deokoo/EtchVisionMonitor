using System.Collections.ObjectModel;
using AutomationFramework.Controls.Localization;
using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;
using AutomationFramework.Presentation.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AutomationFramework.Presentation.ViewModels;

/// <summary>运动控制视图模型：轴列表、轴状态、绝对/相对定位、点动、回零、使能与停止。</summary>
public partial class MotionViewModel : PageViewModelBase
{
    private static readonly TimeSpan OperationTimeout = TimeSpan.FromSeconds(10);

    private readonly IDeviceRegistry _registry;
    private IMotionController? _subscribed;

    public MotionViewModel(IDeviceRegistry devices)
    {
        _registry = devices;
    }

    public override string TitleKey => "Page.Motion";

    public ObservableCollection<AxisItemViewModel> Axes { get; } = new();

    [ObservableProperty]
    private AxisItemViewModel? selectedAxis;

    [ObservableProperty]
    private string controllerName = string.Empty;

    [ObservableProperty]
    private string backendText = string.Empty;

    [ObservableProperty]
    private bool hasController;

    [ObservableProperty]
    private string positionsSummary = string.Empty;

    [ObservableProperty]
    private double targetPosition = 50;

    [ObservableProperty]
    private double moveDistance = 10;

    [ObservableProperty]
    private double jogVelocity = 20;

    partial void OnSelectedAxisChanged(AxisItemViewModel? value)
    {
        if (value is not null)
        {
            TargetPosition = value.Position;
        }
    }

    private IMotionController? ResolveController() => _registry.Devices.OfType<IMotionController>().FirstOrDefault();

    protected override async Task RefreshCoreAsync()
    {
        var controller = ResolveController();
        if (!ReferenceEquals(controller, _subscribed))
        {
            Detach();
            _subscribed = controller;
            Axes.Clear();
            SelectedAxis = null;
            if (controller is not null)
            {
                controller.AxisStatusChanged += OnAxisStatusChanged;
            }
        }

        if (controller is null)
        {
            HasController = false;
            ControllerName = Loc.Instance["Motion.NotConfigured"];
            return;
        }

        HasController = true;
        ControllerName = controller.Name;
        BackendText = Loc.Instance.EnumText("MotionControllerBackend.", controller.Backend);

        var result = await controller.GetAllAxisStatusAsync().WaitAsync(OperationTimeout);
        if (!result.IsSuccess || result.Value is null)
        {
            SetMessage(result.Message, MessageType.Warning);
            return;
        }

        CollectionSync.Synchronize(
            Axes,
            result.Value,
            status => status.Index,
            axis => axis.Index,
            status => new AxisItemViewModel
            {
                Index = status.Index,
                Unit = controller.Axes.Any(axis => axis.Index == status.Index)
                    ? controller.Axes.First(axis => axis.Index == status.Index).Unit
                    : "mm"
            },
            (axis, status) => axis.Update(status));

        SelectedAxis ??= Axes.FirstOrDefault();
        PositionsSummary = string.Join("     ", Axes.Select(axis => $"{axis.Name}  {axis.Position:F3} {axis.Unit}"));
    }

    public override async Task DeactivateAsync()
    {
        await base.DeactivateAsync();
        Detach();
    }

    private void Detach()
    {
        if (_subscribed is not null)
        {
            _subscribed.AxisStatusChanged -= OnAxisStatusChanged;
            _subscribed = null;
        }
    }

    private void OnAxisStatusChanged(object? sender, AxisStatusChangedEventArgs args)
    {
        RunOnUi(() =>
        {
            var axis = Axes.FirstOrDefault(item => item.Index == args.Status.Index);
            if (axis is null || !IsActive)
            {
                return;
            }

            axis.Update(args.Status);
            PositionsSummary = string.Join("     ", Axes.Select(item => $"{item.Name}  {item.Position:F3} {item.Unit}"));
        });
    }

    [RelayCommand]
    private async Task MoveAbsoluteAsync()
    {
        if (SelectedAxis is null || ResolveController() is not { } controller)
        {
            SetMessage(Loc.Instance["Motion.SelectAxis"], MessageType.Warning);
            return;
        }

        await RunBusyAsync(async () => Report(await controller.MoveAbsoluteAsync(SelectedAxis.Index, TargetPosition, cancellationToken: default).WaitAsync(OperationTimeout)));
    }

    [RelayCommand]
    private async Task MoveRelativeAsync()
    {
        if (SelectedAxis is null || ResolveController() is not { } controller)
        {
            SetMessage(Loc.Instance["Motion.SelectAxis"], MessageType.Warning);
            return;
        }

        await RunBusyAsync(async () => Report(await controller.MoveRelativeAsync(SelectedAxis.Index, MoveDistance, cancellationToken: default).WaitAsync(OperationTimeout)));
    }

    [RelayCommand]
    private Task JogPositiveAsync() => JogAsync(MotionDirection.Positive);

    [RelayCommand]
    private Task JogNegativeAsync() => JogAsync(MotionDirection.Negative);

    private async Task JogAsync(MotionDirection direction)
    {
        if (SelectedAxis is null || ResolveController() is not { } controller)
        {
            SetMessage(Loc.Instance["Motion.SelectAxis"], MessageType.Warning);
            return;
        }

        await RunBusyAsync(async () => Report(await controller.JogAsync(SelectedAxis.Index, direction, Math.Max(0.1, JogVelocity)).WaitAsync(OperationTimeout)));
    }

    [RelayCommand]
    private async Task HomeAsync()
    {
        if (SelectedAxis is null || ResolveController() is not { } controller)
        {
            SetMessage(Loc.Instance["Motion.SelectAxis"], MessageType.Warning);
            return;
        }

        await RunBusyAsync(async () => Report(await controller.HomeAsync(SelectedAxis.Index).WaitAsync(OperationTimeout)));
    }

    [RelayCommand]
    private async Task StopAxisAsync()
    {
        if (SelectedAxis is null || ResolveController() is not { } controller)
        {
            SetMessage(Loc.Instance["Motion.SelectAxis"], MessageType.Warning);
            return;
        }

        await RunBusyAsync(async () => Report(await controller.StopAsync(SelectedAxis.Index).WaitAsync(OperationTimeout)));
    }

    [RelayCommand]
    private async Task StopAllAsync()
    {
        if (ResolveController() is not { } controller)
        {
            return;
        }

        await RunBusyAsync(async () => Report(await controller.StopAllAsync().WaitAsync(OperationTimeout)));
    }

    [RelayCommand]
    private async Task EnableAxisAsync()
    {
        if (SelectedAxis is null || ResolveController() is not { } controller)
        {
            SetMessage(Loc.Instance["Motion.SelectAxis"], MessageType.Warning);
            return;
        }

        await RunBusyAsync(async () => Report(await controller.EnableAsync(SelectedAxis.Index).WaitAsync(OperationTimeout)));
    }

    [RelayCommand]
    private async Task DisableAxisAsync()
    {
        if (SelectedAxis is null || ResolveController() is not { } controller)
        {
            SetMessage(Loc.Instance["Motion.SelectAxis"], MessageType.Warning);
            return;
        }

        await RunBusyAsync(async () => Report(await controller.DisableAsync(SelectedAxis.Index).WaitAsync(OperationTimeout)));
    }

    protected override void Dispose(bool disposing) => Detach();
}
