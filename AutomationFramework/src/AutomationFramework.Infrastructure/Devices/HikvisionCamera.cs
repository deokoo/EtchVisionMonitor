using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Services;

namespace AutomationFramework.Infrastructure.Devices;

/// <summary>海康威视相机适配器骨架，缺少 MVS SDK 时以受控结果失败。</summary>
public sealed class HikvisionCamera : VendorCameraBase
{
    /// <summary>构造海康威视相机。</summary>
    /// <param name="configuration">设备配置。</param>
    /// <param name="logger">可选框架日志器。</param>
    public HikvisionCamera(DeviceConfiguration configuration, IFrameworkLogger? logger = null)
        : base(configuration, logger, CameraBackend.Hikvision)
    {
    }

    /// <inheritdoc />
    protected override string SdkName => "海康威视 MVS SDK";
}
