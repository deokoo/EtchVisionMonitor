using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Results;
using AutomationFramework.Core.Services;

namespace AutomationFramework.Infrastructure.Devices;

/// <summary>根据运动控制器后端配置创建控制器实例。</summary>
public sealed class MotionControllerFactory
{
    private readonly IFrameworkLogger? _logger;

    /// <summary>构造运动控制器工厂。</summary>
    public MotionControllerFactory(IFrameworkLogger? logger = null) => _logger = logger;

    /// <summary>按配置中的后端创建控制器。</summary>
    public Result<IMotionController> Create(DeviceConfiguration configuration) =>
        Create(configuration, configuration?.Motion?.Backend ?? MotionControllerBackend.Simulated);

    /// <summary>按指定后端创建控制器。</summary>
    public Result<IMotionController> Create(DeviceConfiguration configuration, MotionControllerBackend backend)
    {
        if (configuration is null)
        {
            return Result<IMotionController>.Fail("设备配置不能为空", "ARGUMENT_NULL");
        }

        IMotionController? controller = backend switch
        {
            MotionControllerBackend.Simulated => new SimulatedMotionController(configuration, _logger),
            MotionControllerBackend.ACS => new AcsMotionController(configuration, _logger),
            MotionControllerBackend.Aerotech => new AerotechMotionController(configuration, _logger),
            MotionControllerBackend.Galil => new GalilMotionController(configuration, _logger),
            MotionControllerBackend.Leadshine => new LeadshineMotionController(configuration, _logger),
            MotionControllerBackend.Googol => new GoogolMotionController(configuration, _logger),
            _ => null!
        };

        return controller is null
            ? Result<IMotionController>.Fail($"未知的运动控制器后端：{backend}", "UNSUPPORTED_MOTION_BACKEND")
            : Result<IMotionController>.Ok(controller, $"已创建 {backend} 运动控制器");
    }
}
