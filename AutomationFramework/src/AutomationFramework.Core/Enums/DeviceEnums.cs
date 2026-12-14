namespace AutomationFramework.Core.Enums;

/// <summary>设备连接状态</summary>
public enum DeviceConnectionState
{
    /// <summary>未初始化</summary>
    NotInitialized,
    /// <summary>已断开</summary>
    Disconnected,
    /// <summary>正在连接</summary>
    Connecting,
    /// <summary>已连接</summary>
    Connected,
    /// <summary>故障</summary>
    Fault,
    /// <summary>正在重连</summary>
    Reconnecting
}

/// <summary>设备运行模式：模拟或真实</summary>
public enum DeviceMode
{
    /// <summary>模拟模式（无硬件调试用）</summary>
    Simulation,
    /// <summary>真实硬件模式</summary>
    Real
}

/// <summary>设备通用状态</summary>
public enum DeviceState
{
    Unknown,
    Idle,
    Preparing,
    Running,
    Paused,
    Completed,
    Alarm,
    Maintenance,
    EmergencyStop,
    Error
}

/// <summary>报警等级</summary>
public enum AlarmLevel
{
    Info,
    Warning,
    Critical,
    Fatal
}

/// <summary>用户权限等级</summary>
public enum PermissionLevel
{
    Operator,
    Engineer,
    Administrator
}

/// <summary>轴类型</summary>
public enum AxisType
{
    Linear,
    Rotary
}

/// <summary>运动方向</summary>
public enum MotionDirection
{
    Positive,
    Negative
}

/// <summary>通信协议类型</summary>
public enum CommunicationProtocol
{
    Serial,
    Tcp,
    Udp,
    ModbusRtu,
    ModbusTcp,
    OpcUa,
    S7,
    MitsubishiMc,
    OmronFins,
    Panasonic,
    SecsGem,
    Custom
}

/// <summary>相机品牌/后端</summary>
public enum CameraBackend
{
    Simulated,
    Hikvision,
    Basler,
    Daheng,
    Generic
}

/// <summary>运动控制器品牌/后端</summary>
public enum MotionControllerBackend
{
    Simulated,
    ACS,
    Aerotech,
    Galil,
    Leadshine,
    Googol,
    Generic
}

/// <summary>工艺子系统类型</summary>
public enum ProcessSubsystemType
{
    RfGenerator,
    MassFlowController,
    VacuumPump,
    PressureGauge,
    TemperatureController
}

/// <summary>主题类型</summary>
public enum AppTheme
{
    Dark,
    Light,
    IndustrialBlue
}

/// <summary>语言类型</summary>
public enum AppLanguage
{
    Chinese,
    English
}

/// <summary>设备分类</summary>
public enum DeviceCategory
{
    /// <summary>通用设备</summary>
    Generic,
    /// <summary>PLC 或工业通信网关</summary>
    Plc,
    /// <summary>IO 模块</summary>
    Io,
    /// <summary>相机</summary>
    Camera,
    /// <summary>运动控制器</summary>
    Motion,
    /// <summary>工艺子系统</summary>
    Process,
    /// <summary>SECS/GEM 主机</summary>
    SecsGem,
    /// <summary>E84 接口</summary>
    E84,
    /// <summary>时间同步服务</summary>
    TimeSync
}

/// <summary>IO 点类型</summary>
public enum IoPointType
{
    DigitalInput,
    DigitalOutput,
    AnalogInput,
    AnalogOutput
}

/// <summary>PLC 数据类型</summary>
public enum PlcDataType
{
    Bit,
    Int16,
    UInt16,
    Int32,
    UInt32,
    Float,
    Double,
    String
}

/// <summary>配方状态</summary>
public enum RecipeStatus
{
    Draft,
    Active,
    Archived
}

/// <summary>报警状态</summary>
public enum AlarmState
{
    Active,
    Acknowledged,
    Cleared
}

/// <summary>日志等级</summary>
public enum LogLevel
{
    Trace,
    Debug,
    Information,
    Warning,
    Error,
    Critical
}

/// <summary>SECS/GEM 通信状态</summary>
public enum SecsGemState
{
    Disabled,
    Disconnected,
    Connected,
    CommunicationEstablished,
    ControlOnline,
    ControlOffline
}

/// <summary>E84 端口状态</summary>
public enum E84PortState
{
    Unknown,
    Idle,
    LoadRequire,
    UnloadRequire,
    Ready,
    HoAvailable,
    EmergencyStop,
    Transferring
}

/// <summary>E84 搬运状态</summary>
public enum E84TransferState
{
    Idle,
    Requested,
    Preparing,
    Transferring,
    Completed,
    Failed,
    Aborted
}

/// <summary>插件生命周期状态</summary>
public enum PluginState
{
    Discovered,
    Loaded,
    Initialized,
    Running,
    Stopped,
    Failed
}
