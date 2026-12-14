using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Results;
using AutomationFramework.Core.Services;

namespace AutomationFramework.Infrastructure.Devices;

/// <summary>
/// 模拟运动控制器：内存位置、软限位、梯形速度曲线与后台状态刷新，无需硬件即可演示完整运动流程。
/// </summary>
public sealed class SimulatedMotionController : MotionControllerBase
{
    /// <summary>构造模拟运动控制器。</summary>
    /// <param name="configuration">设备配置。</param>
    /// <param name="logger">可选框架日志器。</param>
    public SimulatedMotionController(DeviceConfiguration configuration, IFrameworkLogger? logger = null)
        : base(configuration, logger, MotionControllerBackend.Simulated)
    {
    }

    /// <inheritdoc />
    protected override Task<Result> HomeCoreAsync(int axis, CancellationToken cancellationToken)
    {
        lock (SyncRoot)
        {
            var runtime = RuntimeStates[axis];
            runtime.Position = 0;
            runtime.Target = 0;
            runtime.Velocity = 0;
            runtime.IsMoving = false;
        }
        PublishAxisStatus(axis);
        return Task.FromResult(Result.Ok("模拟回零完成"));
    }

    /// <inheritdoc />
    protected override double ComputeStep(AxisRuntimeState runtime, double remaining, double elapsedSeconds)
    {
        var direction = Math.Sign(remaining);
        var distance = Math.Abs(remaining);
        var acceleration = Math.Max(0.001, runtime.Acceleration);
        var currentSpeed = Math.Abs(runtime.Velocity);
        var desiredSpeed = Math.Max(0.001, runtime.CruiseVelocity);

        // 根据剩余距离与当前速度判断加速或减速，形成梯形速度曲线。
        var brakingDistance = currentSpeed * currentSpeed / (2 * acceleration);
        if (distance <= brakingDistance + currentSpeed * elapsedSeconds)
        {
            currentSpeed = Math.Max(0, currentSpeed - acceleration * elapsedSeconds);
        }
        else
        {
            currentSpeed = Math.Min(desiredSpeed, currentSpeed + acceleration * elapsedSeconds);
        }

        var step = Math.Min(distance, currentSpeed * elapsedSeconds);
        runtime.Velocity = direction * (currentSpeed * elapsedSeconds <= distance ? currentSpeed : step / elapsedSeconds);
        return direction * step;
    }
}
