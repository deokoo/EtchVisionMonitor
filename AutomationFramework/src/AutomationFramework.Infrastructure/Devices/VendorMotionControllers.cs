using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Services;

namespace AutomationFramework.Infrastructure.Devices;

/// <summary>ACS 控制器文本命令骨架，命令可通过 Command.* 参数覆盖。</summary>
public sealed class AcsMotionController : CommandMotionControllerBase
{
    /// <summary>构造 ACS 控制器。</summary>
    public AcsMotionController(DeviceConfiguration configuration, IFrameworkLogger? logger = null)
        : base(configuration, logger, MotionControllerBackend.ACS)
    {
    }

    /// <inheritdoc />
    protected override string GetDefaultCommand(string key) => key switch
    {
        "Enable" => "ENABLE {0}",
        "Disable" => "DISABLE {0}",
        "Home" => "HOME {0}",
        "MoveAbsolute" => "MOVEABS {0} {1:F4}",
        "MoveRelative" => "MOVEREL {0} {1:F4}",
        "Jog" => "JOG {0} {1:F4}",
        "Stop" => "STOP {0}",
        "StopAll" => "STOPALL",
        "GetPosition" => "POS? {0}",
        _ => string.Empty
    };
}

/// <summary>Aerotech 控制器文本命令骨架。</summary>
public sealed class AerotechMotionController : CommandMotionControllerBase
{
    /// <summary>构造 Aerotech 控制器。</summary>
    public AerotechMotionController(DeviceConfiguration configuration, IFrameworkLogger? logger = null)
        : base(configuration, logger, MotionControllerBackend.Aerotech)
    {
    }

    /// <inheritdoc />
    protected override string GetDefaultCommand(string key) => key switch
    {
        "Enable" => "ENABLE {0}",
        "Disable" => "DISABLE {0}",
        "Home" => "HOME {0}",
        "MoveAbsolute" => "MOVEABS {0} {1:F4}",
        "MoveRelative" => "MOVEREL {0} {1:F4}",
        "Jog" => "JOG {0} {1:F4}",
        "Stop" => "STOP {0}",
        "StopAll" => "ABORTALL",
        "GetPosition" => "POS {0}?",
        _ => string.Empty
    };
}

/// <summary>Galil 控制器文本命令骨架。</summary>
public sealed class GalilMotionController : CommandMotionControllerBase
{
    /// <summary>构造 Galil 控制器。</summary>
    public GalilMotionController(DeviceConfiguration configuration, IFrameworkLogger? logger = null)
        : base(configuration, logger, MotionControllerBackend.Galil)
    {
    }

    /// <inheritdoc />
    protected override string GetDefaultCommand(string key) => key switch
    {
        "Enable" => "ENA {0}",
        "Disable" => "OFF {0}",
        "Home" => "HM {0}",
        "MoveAbsolute" => "PA {0},{1:F4}",
        "MoveRelative" => "PR {0},{1:F4}",
        "Jog" => "JG {0},{1:F4}",
        "Stop" => "ST {0}",
        "StopAll" => "STALL",
        "GetPosition" => "TP {0}",
        _ => string.Empty
    };
}

/// <summary>雷赛控制器文本命令骨架。</summary>
public sealed class LeadshineMotionController : CommandMotionControllerBase
{
    /// <summary>构造雷赛控制器。</summary>
    public LeadshineMotionController(DeviceConfiguration configuration, IFrameworkLogger? logger = null)
        : base(configuration, logger, MotionControllerBackend.Leadshine)
    {
    }

    /// <inheritdoc />
    protected override string GetDefaultCommand(string key) => key switch
    {
        "Enable" => "EN {0}=1",
        "Disable" => "EN {0}=0",
        "Home" => "HOME {0}",
        "MoveAbsolute" => "ABS {0},{1:F3}",
        "MoveRelative" => "REL {0},{1:F3}",
        "Jog" => "JOG {0},{1:F3}",
        "Stop" => "STOP {0}",
        "StopAll" => "STOPALL",
        "GetPosition" => "GETPOS {0}",
        _ => string.Empty
    };
}

/// <summary>固高控制器文本命令骨架。</summary>
public sealed class GoogolMotionController : CommandMotionControllerBase
{
    /// <summary>构造固高控制器。</summary>
    public GoogolMotionController(DeviceConfiguration configuration, IFrameworkLogger? logger = null)
        : base(configuration, logger, MotionControllerBackend.Googol)
    {
    }

    /// <inheritdoc />
    protected override string GetDefaultCommand(string key) => key switch
    {
        "Enable" => "ENABLE({0})",
        "Disable" => "DISABLE({0})",
        "Home" => "HOME({0})",
        "MoveAbsolute" => "MOVEABS({0},{1:F3})",
        "MoveRelative" => "MOVEREL({0},{1:F3})",
        "Jog" => "JOG({0},{1:F3})",
        "Stop" => "STOP({0})",
        "StopAll" => "STOPALL",
        "GetPosition" => "GETPOS({0})",
        _ => string.Empty
    };
}
