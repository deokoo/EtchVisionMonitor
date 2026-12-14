using System.Reflection;
using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Results;
using AutomationFramework.Core.Services;

namespace AutomationFramework.Infrastructure.Devices;

/// <summary>
/// 统一设备工厂：按分类、通信协议、相机后端、运动控制器后端和模式策略创建模拟或真实设备。
/// PLC 客户端通过约定类型名反射创建，避免与通信层产生编译期耦合。
/// </summary>
public sealed class DeviceFactory : IDeviceFactory
{
    private const string PlcClientNamespace = "AutomationFramework.Infrastructure.Communication.";
    private readonly IDeviceModePolicy? _modePolicy;
    private readonly IFrameworkLogger? _logger;
    private readonly CameraFactory _cameraFactory;
    private readonly MotionControllerFactory _motionFactory;

    /// <summary>构造设备工厂。</summary>
    /// <param name="modePolicy">可选模式策略。</param>
    /// <param name="logger">可选框架日志器。</param>
    public DeviceFactory(IDeviceModePolicy? modePolicy = null, IFrameworkLogger? logger = null)
    {
        _modePolicy = modePolicy;
        _logger = logger;
        _cameraFactory = new CameraFactory(logger);
        _motionFactory = new MotionControllerFactory(logger);
    }

    /// <inheritdoc />
    public Task<Result<IDevice>> CreateAsync(
        DeviceConfiguration configuration,
        DeviceMode? modeOverride = null,
        CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromResult(Result<IDevice>.Fail("创建设备已取消", "CANCELLED"));
        }

        if (configuration is null)
        {
            return Task.FromResult(Result<IDevice>.Fail("设备配置不能为空", "ARGUMENT_NULL"));
        }

        var mode = modeOverride ?? _modePolicy?.ResolveMode(configuration) ?? configuration.Mode;
        var created = CreateDevice(configuration, mode);
        if (!created.IsSuccess || created.Value is null)
        {
            return Task.FromResult(Result<IDevice>.Fail(created.Message, created.ErrorCode));
        }

        var device = created.Value;
        if (device is IRuntimeModeDevice modeDevice)
        {
            modeDevice.ApplyMode(mode);
        }
        return Task.FromResult(Result<IDevice>.Ok(device, $"已创建 {configuration.Category} 设备 {device.Id}"));
    }

    private Result<IDevice> CreateDevice(DeviceConfiguration configuration, DeviceMode mode)
    {
        switch (configuration.Category)
        {
            case DeviceCategory.Plc:
                return CreatePlcDevice(configuration, mode);

            case DeviceCategory.Camera:
                {
                    var backend = configuration.Camera?.Backend ?? CameraBackend.Simulated;
                    if (mode == DeviceMode.Simulation && backend is CameraBackend.Generic or CameraBackend.Simulated)
                    {
                        backend = CameraBackend.Simulated;
                    }

                    // 真实模式下不能把模拟相机伪装成真实设备；应当明确失败，由管理器回退到模拟并给出提示。
                    if (mode == DeviceMode.Real && backend is CameraBackend.Generic or CameraBackend.Simulated)
                    {
                        return Result<IDevice>.Fail(
                            $"相机 {configuration.Id} 未配置真实后端（当前为 {backend}）",
                            "UNSUPPORTED_CAMERA_BACKEND");
                    }

                    var result = _cameraFactory.Create(configuration, backend);
                    return result.IsSuccess && result.Value is not null
                        ? Result<IDevice>.Ok(result.Value, result.Message)
                        : Result<IDevice>.Fail(result.Message, result.ErrorCode);
                }

            case DeviceCategory.Motion:
                {
                    var backend = configuration.Motion?.Backend ?? MotionControllerBackend.Simulated;
                    if (mode == DeviceMode.Simulation && backend is MotionControllerBackend.Generic or MotionControllerBackend.Simulated)
                    {
                        backend = MotionControllerBackend.Simulated;
                    }

                    // 真实模式下不能把模拟运动控制器伪装成真实设备。
                    if (mode == DeviceMode.Real && backend is MotionControllerBackend.Generic or MotionControllerBackend.Simulated)
                    {
                        return Result<IDevice>.Fail(
                            $"运动控制器 {configuration.Id} 未配置真实后端（当前为 {backend}）",
                            "UNSUPPORTED_MOTION_BACKEND");
                    }

                    var result = _motionFactory.Create(configuration, backend);
                    return result.IsSuccess && result.Value is not null
                        ? Result<IDevice>.Ok(result.Value, result.Message)
                        : Result<IDevice>.Fail(result.Message, result.ErrorCode);
                }

            case DeviceCategory.Io:
                return mode == DeviceMode.Simulation
                    ? Result<IDevice>.Ok(new SimulatedIoModule(configuration, _logger))
                    : Result<IDevice>.Fail($"IO 模块 {configuration.Id} 未配置真实实现", "UNSUPPORTED_IO");

            case DeviceCategory.Process:
                return mode == DeviceMode.Simulation
                    ? Result<IDevice>.Ok(new SimulatedProcessSubsystem(configuration, _logger))
                    : Result<IDevice>.Fail($"工艺子系统 {configuration.Id} 未配置真实实现", "UNSUPPORTED_PROCESS");

            case DeviceCategory.SecsGem:
                return Result<IDevice>.Ok(mode == DeviceMode.Simulation
                    ? new SimulatedSecsGemHost(configuration, _logger)
                    : new HsmsSecsGemHost(configuration, _logger));

            case DeviceCategory.E84:
                return Result<IDevice>.Ok(mode == DeviceMode.Simulation
                    ? new SimulatedE84Interface(configuration, _logger)
                    : new TcpE84Interface(configuration, _logger));

            case DeviceCategory.TimeSync:
                return Result<IDevice>.Ok(new SystemTimeSync(configuration, _logger));

            default:
                return Result<IDevice>.Fail(
                    $"不支持的设备分类：{configuration.Category}",
                    "UNSUPPORTED_CATEGORY");
        }
    }

    private Result<IDevice> CreatePlcDevice(DeviceConfiguration configuration, DeviceMode mode)
    {
        string? className;
        if (mode == DeviceMode.Simulation)
        {
            className = "SimulatedPlcClient";
        }
        else
        {
            var protocol = configuration.Channel?.Protocol ?? CommunicationProtocol.Custom;
            className = protocol switch
            {
                CommunicationProtocol.Serial => "ModbusRtuPlcClient",
                CommunicationProtocol.ModbusRtu => "ModbusRtuPlcClient",
                CommunicationProtocol.Tcp => "ModbusTcpPlcClient",
                CommunicationProtocol.Udp => "ModbusTcpPlcClient",
                CommunicationProtocol.ModbusTcp => "ModbusTcpPlcClient",
                CommunicationProtocol.OpcUa => "OpcUaPlcClient",
                CommunicationProtocol.S7 => "S7PlcClient",
                CommunicationProtocol.MitsubishiMc => "MitsubishiMcPlcClient",
                CommunicationProtocol.OmronFins => "OmronFinsPlcClient",
                CommunicationProtocol.Panasonic => "PanasonicPlcClient",
                CommunicationProtocol.Custom => configuration.GetParameter("PlcClient"),
                _ => null
            };
        }

        if (string.IsNullOrWhiteSpace(className))
        {
            return Result<IDevice>.Fail(
                $"无法根据协议 {configuration.Channel?.Protocol} 识别 PLC 客户端",
                "UNSUPPORTED_PROTOCOL");
        }

        var type = typeof(DeviceBase).Assembly.GetType(PlcClientNamespace + className);
        if (type is null)
        {
            return Result<IDevice>.Fail($"未找到 PLC 客户端类型：{className}", "TYPE_NOT_FOUND");
        }

        try
        {
            var instance = Activator.CreateInstance(type, new object?[] { configuration, _logger });
            return instance is IDevice device
                ? Result<IDevice>.Ok(device, $"已创建 PLC 客户端 {className}")
                : Result<IDevice>.Fail($"PLC 客户端 {className} 未实现 IDevice", "INVALID_DEVICE_TYPE");
        }
        catch (TargetInvocationException ex)
        {
            _logger?.Log(LogLevel.Error, $"创建 PLC 客户端 {className} 失败", ex.InnerException ?? ex, null, nameof(DeviceFactory));
            return Result<IDevice>.Fail(
                $"创建 PLC 客户端 {className} 失败：{ex.InnerException?.Message ?? ex.Message}",
                "CREATE_FAILED");
        }
        catch (Exception ex)
        {
            _logger?.Log(LogLevel.Error, $"创建 PLC 客户端 {className} 失败", ex, null, nameof(DeviceFactory));
            return Result<IDevice>.Fail($"创建 PLC 客户端 {className} 失败：{ex.Message}", "CREATE_FAILED");
        }
    }
}
