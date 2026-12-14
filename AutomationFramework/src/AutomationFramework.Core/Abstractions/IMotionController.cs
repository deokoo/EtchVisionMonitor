using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;
using AutomationFramework.Core.Results;

namespace AutomationFramework.Core.Abstractions;

/// <summary>运动控制器统一契约，支持 ACS/Aerotech/Galil/雷赛/固高/模拟平台</summary>
public interface IMotionController : IDevice
{
    MotionControllerBackend Backend { get; }
    IReadOnlyList<AxisConfiguration> Axes { get; }

    Task<Result> EnableAsync(int axis, CancellationToken cancellationToken = default);
    Task<Result> DisableAsync(int axis, CancellationToken cancellationToken = default);
    Task<Result> HomeAsync(int axis, CancellationToken cancellationToken = default);
    Task<Result> MoveAbsoluteAsync(int axis, double position, MotionProfile? profile = null, CancellationToken cancellationToken = default);
    Task<Result> MoveRelativeAsync(int axis, double distance, MotionProfile? profile = null, CancellationToken cancellationToken = default);
    Task<Result> JogAsync(int axis, MotionDirection direction, double velocity, CancellationToken cancellationToken = default);
    Task<Result> StopAsync(int axis, CancellationToken cancellationToken = default);
    Task<Result> StopAllAsync(CancellationToken cancellationToken = default);
    Task<Result<double>> GetPositionAsync(int axis, CancellationToken cancellationToken = default);
    Task<Result<AxisStatus>> GetAxisStatusAsync(int axis, CancellationToken cancellationToken = default);
    Task<Result<IReadOnlyList<AxisStatus>>> GetAllAxisStatusAsync(CancellationToken cancellationToken = default);

    event EventHandler<AxisStatusChangedEventArgs>? AxisStatusChanged;
}
