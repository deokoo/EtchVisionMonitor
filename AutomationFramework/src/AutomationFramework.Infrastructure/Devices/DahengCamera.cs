using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Services;

namespace AutomationFramework.Infrastructure.Devices;

/// <summary>大恒相机适配器骨架，缺少 Galaxy SDK 时以受控结果失败。</summary>
public sealed class DahengCamera : VendorCameraBase
{
    /// <summary>构造大恒相机。</summary>
    /// <param name="configuration">设备配置。</param>
    /// <param name="logger">可选框架日志器。</param>
    public DahengCamera(DeviceConfiguration configuration, IFrameworkLogger? logger = null)
        : base(configuration, logger, CameraBackend.Daheng)
    {
    }

    /// <inheritdoc />
    protected override string SdkName => "大恒 Galaxy SDK";
}
