using AutomationFramework.Core.Enums;

namespace AutomationFramework.Infrastructure;

/// <summary>
/// 工厂创建设备后统一写入实际运行模式的内部契约。
/// 设备基类与 PLC 客户端基类都实现它，避免 PLC 在模式切换后仍上报配置中的旧模式。
/// </summary>
internal interface IRuntimeModeDevice
{
    void ApplyMode(DeviceMode mode);
}
