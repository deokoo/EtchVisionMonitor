using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Results;
using AutomationFramework.Core.Services;

namespace AutomationFramework.Infrastructure.Devices;

/// <summary>根据相机后端配置创建相机实例。</summary>
public sealed class CameraFactory
{
    private readonly IFrameworkLogger? _logger;

    /// <summary>构造相机工厂。</summary>
    /// <param name="logger">可选框架日志器。</param>
    public CameraFactory(IFrameworkLogger? logger = null) => _logger = logger;

    /// <summary>按配置中的相机后端创建相机。</summary>
    public Result<ICamera> Create(DeviceConfiguration configuration) =>
        Create(configuration, configuration?.Camera?.Backend ?? CameraBackend.Simulated);

    /// <summary>按指定相机后端创建相机。</summary>
    public Result<ICamera> Create(DeviceConfiguration configuration, CameraBackend backend)
    {
        if (configuration is null)
        {
            return Result<ICamera>.Fail("设备配置不能为空", "ARGUMENT_NULL");
        }

        switch (backend)
        {
            case CameraBackend.Simulated:
                return Result<ICamera>.Ok(new SimulatedCamera(configuration, _logger), "已创建模拟相机");
            case CameraBackend.Hikvision:
                return Result<ICamera>.Ok(new HikvisionCamera(configuration, _logger), "已创建海康相机");
            case CameraBackend.Basler:
                return Result<ICamera>.Ok(new BaslerCamera(configuration, _logger), "已创建 Basler 相机");
            case CameraBackend.Daheng:
                return Result<ICamera>.Ok(new DahengCamera(configuration, _logger), "已创建大恒相机");
            default:
                return Result<ICamera>.Fail($"未知的相机后端：{backend}", "UNSUPPORTED_CAMERA_BACKEND");
        }
    }

    /// <summary>尝试按相机后端创建相机，未知后端返回失败结果。</summary>
    public Result<ICamera> TryCreate(DeviceConfiguration configuration, CameraBackend backend) =>
        Create(configuration, backend);
}
