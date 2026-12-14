using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Services;

namespace AutomationFramework.Infrastructure.Devices;

/// <summary>Basler 相机适配器骨架，缺少 pylon SDK 时以受控结果失败。</summary>
public sealed class BaslerCamera : VendorCameraBase
{
    /// <summary>构造 Basler 相机。</summary>
    /// <param name="configuration">设备配置。</param>
    /// <param name="logger">可选框架日志器。</param>
    public BaslerCamera(DeviceConfiguration configuration, IFrameworkLogger? logger = null)
        : base(configuration, logger, CameraBackend.Basler)
    {
    }

    /// <inheritdoc />
    protected override string SdkName => "Basler pylon SDK";
}
