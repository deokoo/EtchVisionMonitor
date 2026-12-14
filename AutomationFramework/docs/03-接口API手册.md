# 03 接口 API 手册

> 面向二次开发者：Core 主要接口说明、`Result` 约定、常用调用示例、扩展步骤。
> 所有示例代码基于实际源码中的类型与方法签名，命名空间以源码为准。

## 目录

- [1. Result 约定](#1-result-约定)
- [2. 设备核心接口](#2-设备核心接口)
- [3. 专用设备接口](#3-专用设备接口)
- [4. 工厂 / 注册 / 模式策略](#4-工厂--注册--模式策略)
- [5. 应用服务接口与类](#5-应用服务接口与类)
- [6. 存储 / 日志 / 事件 / 会话接口](#6-存储--日志--事件--会话接口)
- [7. 插件接口](#7-插件接口)
- [8. 常用调用示例](#8-常用调用示例)
- [9. 扩展新设备 / 协议 / 插件的步骤](#9-扩展新设备--协议--插件的步骤)

---

## 1. Result 约定

### 1.1 定义（Core/Results/Result.cs）

```csharp
public class Result
{
    public bool IsSuccess { get; init; }
    public string Message { get; init; } = string.Empty;
    public string ErrorCode { get; init; } = string.Empty;
    public DateTime Timestamp { get; init; } = DateTime.Now;

    public static Result Ok(string message = "") => ...
    public static Result Fail(string message, string errorCode = "") => ...
}

public class Result<T> : Result
{
    public T? Value { get; init; }
    public static Result<T> Ok(T value, string message = "") => ...
    public new static Result<T> Fail(string message, string errorCode = "") => ...
}
```

### 1.2 使用约定

- **不要用异常做业务分支**：所有对外 API（设备、服务、插件、存储）返回 `Result` / `Result<T>`，调用方先检查 `IsSuccess`。
- **ErrorCode 用于机器判断**：源码中已使用的错误码示例：`CANCELLED`、`DISPOSED`、`NOT_CONNECTED`、`DEVICE_OPERATION_FAILED`、`STATUS_FAILED`、`UNSUPPORTED_IO`、`UNSUPPORTED_PROCESS`、`UNSUPPORTED_CATEGORY`、`UNSUPPORTED_PROTOCOL`、`TYPE_NOT_FOUND`、`CREATE_FAILED`、`FLOW_ACTION_NOT_REGISTERED`、`FLOW_CONDITION_NOT_MET`、`SCRIPT_EMPTY`、`SCRIPT_EXECUTION_FAILED`、`RECIPE_ID_REQUIRED`、`RECIPE_NAME_REQUIRED`、`RECIPE_STEP_DUPLICATED`、`PLUGIN_DISCOVER_FAILED`、`PLUGIN_INIT_FAILED`、`PLUGIN_START_FAILED`、`PLUGIN_STOP_FAILED`。
- **泛型失败时 `Value` 为 `default`**（引用类型为 `null`）；成功时才读取 `Value`。
- **异常转换**：`PlcClientBase.GuardAsync` 把未处理异常转成 `Fail`；`FrameworkLogger`、`EventBus`、`DatabaseInitializer`、插件宿主等基础设施内部吞掉异常，不向上传播。
- **幂等语义**：`DeviceBase.InitializeAsync`（已初始化）、`ConnectAsync`（已连接）、`DisconnectAsync`（未连接）、`StopAsync`（Idle/Unknown）直接返回 `Ok`，不会重复触发状态变化。

---

## 2. 设备核心接口

### 2.1 `IDevice`（所有设备的统一契约）

```csharp
namespace AutomationFramework.Core.Abstractions;

public interface IDevice : IAsyncDisposable
{
    string Id { get; }
    string Name { get; }
    DeviceCategory Category { get; }
    DeviceMode Mode { get; }
    DeviceState State { get; }
    DeviceConnectionState ConnectionState { get; }
    bool IsHealthy { get; }
    DeviceConfiguration Configuration { get; }

    Task<Result> InitializeAsync(CancellationToken cancellationToken = default);
    Task<Result> ConnectAsync(CancellationToken cancellationToken = default);
    Task<Result> DisconnectAsync(CancellationToken cancellationToken = default);
    Task<Result> StartAsync(CancellationToken cancellationToken = default);
    Task<Result> StopAsync(CancellationToken cancellationToken = default);
    Task<Result<DeviceStatus>> GetStatusAsync(CancellationToken cancellationToken = default);

    event EventHandler<DeviceStatusChangedEventArgs>? StatusChanged;
}
```

典型顺序：`InitializeAsync → ConnectAsync → StartAsync → ... → StopAsync → DisconnectAsync → DisposeAsync`。

### 2.2 `IDeviceChannel`（字节通道）

```csharp
public interface IDeviceChannel : IAsyncDisposable
{
    string Id { get; }
    CommunicationProtocol Protocol { get; }
    ChannelConfiguration Configuration { get; }
    bool IsOpen { get; }

    Task<Result> OpenAsync(CancellationToken ct = default);
    Task<Result> CloseAsync(CancellationToken ct = default);
    Task<Result<int>> WriteAsync(ReadOnlyMemory<byte> data, CancellationToken ct = default);
    Task<Result<byte[]>> ReadAsync(int count, CancellationToken ct = default);
    Task<Result<byte[]>> QueryAsync(ReadOnlyMemory<byte> request, int expectedCount, CancellationToken ct = default);
}
```

`ChannelFactory.Create(config)` 的选择规则：

| 条件 | 实现 |
| --- | --- |
| `Options["Simulated"] == "true"` | `SimulatedChannel` |
| `Protocol` 为 `Serial` / `ModbusRtu` | `SerialPortChannel` |
| `Protocol` 为 `Udp` | `UdpChannel` |
| 其他 | `TcpChannel` |

### 2.3 关键模型速查

- `DeviceStatus`：`Id/Name/Mode/State/ConnectionState/IsHealthy/Message/Timestamp/Details`。
- `DeviceStatusChangedEventArgs`：`DeviceId`、`Status`（均 `required`）。
- `DeviceModeChangedEventArgs`：`DeviceId`、`Mode`、`Reason`。
- 枚举见 `Core/Enums/DeviceEnums.cs`，包括 `DeviceCategory`（Generic/Plc/Io/Camera/Motion/Process/SecsGem/E84/TimeSync）、`DeviceState`（10 值）、`DeviceConnectionState`（6 值）、`DeviceMode`（Simulation/Real）。

---

## 3. 专用设备接口

### 3.1 `ICamera`

```csharp
public interface ICamera : IDevice
{
    CameraBackend Backend { get; }
    CameraSettings Settings { get; }
    CameraCapabilities Capabilities { get; }
    bool IsLive { get; }

    Task<Result<CameraFrame>> CaptureAsync(CancellationToken ct = default);
    Task<Result> StartLiveAsync(CancellationToken ct = default);
    Task<Result> StopLiveAsync(CancellationToken ct = default);
    Task<Result> TriggerAsync(CancellationToken ct = default);
    Task<Result> ApplySettingsAsync(CameraSettings settings, CancellationToken ct = default);

    event EventHandler<CameraFrame>? FrameCaptured;
}
```

`CameraFrame` 携带裸 `byte[] Data` 与 `Width/Height/BytesPerPixel/PixelFormat/FrameId/Timestamp`，Core 不引用 WPF 图像类型。

### 3.2 `IMotionController`

```csharp
public interface IMotionController : IDevice
{
    MotionControllerBackend Backend { get; }
    IReadOnlyList<AxisConfiguration> Axes { get; }

    Task<Result> EnableAsync(int axis, CancellationToken ct = default);
    Task<Result> DisableAsync(int axis, CancellationToken ct = default);
    Task<Result> HomeAsync(int axis, CancellationToken ct = default);
    Task<Result> MoveAbsoluteAsync(int axis, double position, MotionProfile? profile = null, CancellationToken ct = default);
    Task<Result> MoveRelativeAsync(int axis, double distance, MotionProfile? profile = null, CancellationToken ct = default);
    Task<Result> JogAsync(int axis, MotionDirection direction, double velocity, CancellationToken ct = default);
    Task<Result> StopAsync(int axis, CancellationToken ct = default);
    Task<Result> StopAllAsync(CancellationToken ct = default);
    Task<Result<double>> GetPositionAsync(int axis, CancellationToken ct = default);
    Task<Result<AxisStatus>> GetAxisStatusAsync(int axis, CancellationToken ct = default);
    Task<Result<IReadOnlyList<AxisStatus>>> GetAllAxisStatusAsync(CancellationToken ct = default);

    event EventHandler<AxisStatusChangedEventArgs>? AxisStatusChanged;
}
```

轴索引从 `0` 开始；`MotionControllerBase` 校验 `0 <= axis < AxisCount`，并对目标位置按软限位 `Math.Clamp`。

### 3.3 `IPlcClient`（工业 PLC 读写）

```csharp
public interface IPlcClient : IDevice
{
    CommunicationProtocol Protocol { get; }

    Task<Result<bool>> ReadBitAsync(string address, CancellationToken ct = default);
    Task<Result<short>> ReadInt16Async(string address, CancellationToken ct = default);
    Task<Result<ushort>> ReadUInt16Async(string address, CancellationToken ct = default);
    Task<Result<int>> ReadInt32Async(string address, CancellationToken ct = default);
    Task<Result<uint>> ReadUInt32Async(string address, CancellationToken ct = default);
    Task<Result<float>> ReadFloatAsync(string address, CancellationToken ct = default);
    Task<Result<double>> ReadDoubleAsync(string address, CancellationToken ct = default);
    Task<Result<string>> ReadStringAsync(string address, int length, CancellationToken ct = default);
    Task<Result<IReadOnlyList<PlcTagValue>>> ReadTagsAsync(IEnumerable<PlcTag> tags, CancellationToken ct = default);

    Task<Result> WriteBitAsync(string address, bool value, CancellationToken ct = default);
    // WriteInt16/UInt16/Int32/UInt32/Float/Double/String 签名类似
    Task<Result> WriteTagsAsync(IEnumerable<PlcTagWrite> writes, CancellationToken ct = default);
}
```

### 3.4 其他专用接口

| 接口 | 主要 API |
| --- | --- |
| `IIoModule` | `Points`、`ReadAllAsync`、`ReadDigitalAsync`、`WriteDigitalAsync`、`ReadAnalogAsync`、`WriteAnalogAsync`、`ValueChanged` |
| `IProcessSubsystem` | `Type`、`EnableAsync`、`DisableAsync`、`SetParameterAsync`、`ReadParameterAsync`、`ReadTelemetryAsync` |
| `ISecsGemHost` | `CommunicationState`、`SetControlStateAsync`、`SendAsync`、`SendAndWaitReplyAsync`、`ReplyAsync`、`ReportAlarmAsync`、`ClearAlarmAsync`、`SendTerminalMessageAsync` + 4 事件 |
| `IE84Interface` | `PortState`、`ReadSignalsAsync`、`WriteSignalsAsync`、`SetSignalAsync`、`RequestTransferAsync`、`AbortTransferAsync` + `SignalChanged` / `TransferStateChanged` |
| `ITimeSync` | `Now`、`LastSyncedAt`、`TimeSource`、`SyncAsync` |

---

## 4. 工厂 / 注册 / 模式策略

### 4.1 `IDeviceFactory` / `IDeviceRegistry`

```csharp
public interface IDeviceFactory
{
    Task<Result<IDevice>> CreateAsync(DeviceConfiguration configuration,
        DeviceMode? modeOverride = null, CancellationToken ct = default);
}

public interface IDeviceRegistry
{
    IReadOnlyCollection<IDevice> Devices { get; }
    Task<Result> RegisterAsync(IDevice device, CancellationToken ct = default);
    Task<Result> UnregisterAsync(string deviceId, CancellationToken ct = default);
    Task<Result<IDevice>> GetAsync(string deviceId, CancellationToken ct = default);
    Task<Result<TDevice>> GetAsync<TDevice>(string deviceId, CancellationToken ct = default)
        where TDevice : class, IDevice;
    Task<Result<IReadOnlyCollection<IDevice>>> GetByCategoryAsync(DeviceCategory category, CancellationToken ct = default);
    Task<Result<IReadOnlyList<DeviceStatus>>> GetAllStatusAsync(CancellationToken ct = default);
    event EventHandler<DeviceStatusChangedEventArgs>? DeviceStatusChanged;
}
```

- `RegisterAsync` 拒绝空 Id（`INVALID_DEVICE`）与重复 Id（`DUPLICATE_DEVICE`），并订阅设备 `StatusChanged` 转发到注册中心。
- `GetAsync<TDevice>` 类型不匹配返回 `TYPE_MISMATCH`；未找到返回 `DEVICE_NOT_FOUND`。

### 4.2 `IDeviceModePolicy`

```csharp
public interface IDeviceModePolicy
{
    DeviceMode GlobalMode { get; }
    IReadOnlyDictionary<string, DeviceMode> Overrides { get; }
    event EventHandler<DeviceModeChangedEventArgs>? ModeChanged;

    DeviceMode ResolveMode(string deviceId);
    DeviceMode ResolveMode(DeviceConfiguration configuration);
    void SetGlobalMode(DeviceMode mode, string? reason = null);
    void SetDeviceMode(string deviceId, DeviceMode? mode, string? reason = null);
    void ClearDeviceMode(string deviceId);
}
```

解析优先级：`设备覆盖 > 全局模式`；`SetDeviceMode(id, null)` 等价于 `ClearDeviceMode(id)`。

---

## 5. 应用服务接口与类

### 5.1 `EquipmentController`（批量生命周期）

| 方法 | 行为 |
| --- | --- |
| `InitializeAllAsync` | 对所有注册设备调用 `InitializeAsync` |
| `ConnectAllAsync` | 全部连接成功后 `State=Idle` |
| `StartAllAsync` | 全部启动成功后 `State=Running` |
| `StopAllAsync` | 停止后 `State=Idle`（即使有失败也置 Idle） |
| `ShutdownAsync` | StopAll + 全部 Disconnect，最终 `State=Unknown` |
| `GetStatusesAsync` | 转发 `IDeviceRegistry.GetAllStatusAsync` |

所有批量方法内部顺序遍历（非并行），任一设备失败会记录 Warning 并在结束时返回 `Result.Fail("设备 {id} {动作}失败：...", "DEVICE_OPERATION_FAILED")`。

### 5.2 `EquipmentStateMachine`

```csharp
var machine = new EquipmentStateMachine(DeviceState.Unknown);
bool ok = machine.TryTransition(DeviceState.Idle, out var error); // true
ok = machine.TryTransition(DeviceState.Completed, out error);      // false，"不允许从 Idle 切换到 Completed"
```

`AllowedTargets` 返回当前状态允许的目标集合；状态变化触发 `StateChanged`。合法迁移表见 [设备生命周期状态图](diagrams/device-lifecycle.mmd)。

### 5.3 `FlowEngine` / `IScriptEngine`

```csharp
public delegate Task<Result> FlowStepHandler(
    RecipeStep step,
    IReadOnlyDictionary<string, object?> context,
    CancellationToken cancellationToken);

public interface IScriptEngine
{
    Task<Result> ExecuteAsync(string script,
        IReadOnlyDictionary<string, object?>? globals = null, CancellationToken ct = default);
    Task<Result<T>> EvaluateAsync<T>(string expression,
        IReadOnlyDictionary<string, object?>? globals = null, CancellationToken ct = default);
}
```

`FlowEngine.RegisterHandler(action, handler)` 注册动作（大小写不敏感）；`Action` 分派规则：

- `lua:<script>` → `IScriptEngine.ExecuteAsync(script, context)`；
- `if:<expression>` → `IScriptEngine.EvaluateAsync<bool>`，为 `true` 时 `Ok("条件满足")`，否则 `Fail(..., "FLOW_CONDITION_NOT_MET")`；
- 已注册的具名 action → 调用处理器；
- 空 action → 跳过（`Ok("空步骤已跳过")`）；
- 其他 → `Fail("未注册的动作：{action}", "FLOW_ACTION_NOT_REGISTERED")`。

### 5.4 `AlarmService` / `RecipeService`

- `AlarmService`：`RaiseAsync(code, message, level=Warning, deviceId?, source?)`、`AcknowledgeAsync(alarmId, user)`、`ClearAsync(alarmId, user)`、`GetActiveAsync()`。
- `RecipeService`：`GetAllAsync`、`GetActiveAsync`、`SaveAsync`（校验）、`ActivateAsync`、`DeleteAsync`；成功后写审计。

---

## 6. 存储 / 日志 / 事件 / 会话接口

| 接口 | 方法摘要 |
| --- | --- |
| `IDataLogger` | `WriteAsync(DataRecord)`、`WriteRangeAsync(IEnumerable<DataRecord>)`、`QueryAsync(category, from, to)` |
| `IRecipeStore` | `GetAllAsync`、`GetAsync(id)`、`SaveAsync`、`DeleteAsync`、`ActivateAsync`、`GetActiveAsync` |
| `IAlarmSink` | `RaiseAsync`、`AcknowledgeAsync`、`ClearAsync`、`GetActiveAsync`、`QueryAsync(from, to)` + `AlarmChanged` |
| `IAuditLogger` | `WriteAsync(AuditEntry)`、`QueryAsync(from, to, user?)` |
| `IPmStore` | `GetTasksAsync`、`GetDueTasksAsync`、`SaveTaskAsync`、`RecordMaintenanceAsync`、`GetRecordsAsync(taskId)` |
| `IEventBus` | `Publish<TEvent>(evt)`、`Subscribe<TEvent>(Action<TEvent>) → IDisposable` |
| `IFrameworkLogger` | `Log(LogLevel, message, exception?, properties?, source?)` |
| `IThemeService` | `CurrentTheme`、`SupportedThemes`、`ChangeTheme`、`ThemeChanged` |
| `ILocalizationService` | `CurrentLanguage`、`SupportedLanguages`、`GetString(key, args)`、`ChangeLanguage`、`Reload`、`LanguageChanged` |
| `IUserSession` | `CurrentUser`、`IsAuthenticated`、`HasPermission`、`SignInAsync`、`SignOutAsync`、`UserChanged` |
| `ITimeSync` | `Now`、`LastSyncedAt`、`TimeSource`、`SyncAsync` |

---

## 7. 插件接口

```csharp
namespace AutomationFramework.Core.Plugins;

public interface IPlugin
{
    PluginDescriptor Descriptor { get; }
    Task InitializeAsync(IPluginContext context, CancellationToken ct = default);
    Task StartAsync(CancellationToken ct = default);
    Task StopAsync(CancellationToken ct = default);
}

public interface IPluginContext
{
    IServiceProvider Services { get; }
    IFrameworkLogger Logger { get; }
    IEventBus EventBus { get; }
    IDeviceRegistry Devices { get; }
    IReadOnlyDictionary<string, string> Settings { get; }
}

public interface IPluginHost
{
    IReadOnlyCollection<PluginDescriptor> Plugins { get; }
    Task<Result<IReadOnlyCollection<PluginDescriptor>>> DiscoverAsync(CancellationToken ct = default);
    Task<Result> LoadAsync(CancellationToken ct = default);
    Task<Result> StartAsync(CancellationToken ct = default);
    Task<Result> StopAsync(CancellationToken ct = default);
    event EventHandler<PluginDescriptor>? PluginStateChanged;
}
```

`PluginDescriptor` 字段：`Id`、`Name`、`Version`、`Description`、`Author`、`Dependencies`、`State`（`PluginState`）。

---

## 8. 常用调用示例

### 8.1 检查 Result

```csharp
using AutomationFramework.Core.Results;

var result = await device.ConnectAsync();
if (!result.IsSuccess)
{
    logger.Log(LogLevel.Error, $"连接失败：{result.Message}（{result.ErrorCode}）");
    return;
}
logger.Log(LogLevel.Information, result.Message);
```

### 8.2 通过注册中心创建并使用模拟 PLC

```csharp
using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Infrastructure.Devices;

var config = new DeviceConfiguration
{
    Id = "plc.demo",
    Name = "演示 PLC",
    Category = DeviceCategory.Plc,
    Mode = DeviceMode.Simulation,
    Channel = new ChannelConfiguration { Protocol = CommunicationProtocol.ModbusTcp }
};

IDeviceFactory factory = new DeviceFactory();
var created = await factory.CreateAsync(config);
if (created.IsSuccess && created.Value is IPlcClient plc)
{
    await plc.InitializeAsync();
    await plc.ConnectAsync();
    await plc.WriteFloatAsync("D100", 12.5f);
    var read = await plc.ReadFloatAsync("D100");
    Console.WriteLine(read.Value); // 12.5（模拟客户端内存字典）
}
```

### 8.3 使用模式策略

```csharp
using AutomationFramework.Core.Enums;
using AutomationFramework.Infrastructure.Devices;

var policy = new DeviceModePolicy();                 // 默认 GlobalMode = Simulation
policy.SetGlobalMode(DeviceMode.Real, "切换到实机");
policy.SetDeviceMode("camera.sim", DeviceMode.Simulation, "相机仍用模拟");

policy.ResolveMode("camera.sim"); // Simulation（设备覆盖优先）
policy.ResolveMode("motion.sim"); // Real（回退全局）
policy.ModeChanged += (_, args) => Console.WriteLine($"{args.DeviceId} → {args.Mode}");
```

### 8.4 状态机迁移

```csharp
using AutomationFramework.Application.Services;
using AutomationFramework.Core.Enums;

var machine = new EquipmentStateMachine();
machine.TryTransition(DeviceState.Idle, out _);        // true
machine.TryTransition(DeviceState.Running, out _);     // true
machine.TryTransition(DeviceState.Completed, out _);   // true
machine.TryTransition(DeviceState.Idle, out _);        // true（Completed → Idle 合法）
```

### 8.5 注册 / 查询设备

```csharp
using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Enums;
using AutomationFramework.Infrastructure.Devices;

IDeviceRegistry registry = new DeviceRegistry();
await registry.RegisterAsync(device);
var all = await registry.GetAllStatusAsync();
var cameras = await registry.GetByCategoryAsync(DeviceCategory.Camera);
var typed = await registry.GetAsync<ICamera>("camera.sim");
```

### 8.6 FlowEngine + Lua

```csharp
using AutomationFramework.Application.Services;
using AutomationFramework.Core.Models;
using AutomationFramework.Core.Results;
using AutomationFramework.Infrastructure.Services;

using var lua = new LuaScriptEngine();
var flow = new FlowEngine(lua, new NullFrameworkLogger());

flow.RegisterHandler("move", (step, context, ct) =>
{
    // 具体业务：从 step.Parameters 取参数并驱动设备
    return Task.FromResult(Result.Ok("移动完成"));
});

var recipe = new Recipe
{
    Id = "demo",
    Name = "演示流程",
    Steps = new[]
    {
        new RecipeStep { Order = 1, Name = "Lua 赋值", Action = "lua: x = 1 + 2" },
        new RecipeStep { Order = 2, Name = "条件判断", Action = "if: x == 3" },
        new RecipeStep { Order = 3, Name = "移动", Action = "move" }
    }
};

var result = await flow.ExecuteAsync(recipe);
// result.IsSuccess == true，result.Logs 含每步日志
```

`FlowExecutionResult`：`IsSuccess`、`Message`、`FailedStep`、`Logs`、`StartedAt`、`FinishedAt`；工厂 `Ok(logs, message)` / `Fail(failedStep, message, logs)`。

### 8.7 事件总线

```csharp
using AutomationFramework.Core.Models;
using AutomationFramework.Core.Services;
using AutomationFramework.Infrastructure.Services;

IEventBus bus = new EventBus();
using var subscription = bus.Subscribe<AlarmEvent>(alarm =>
    Console.WriteLine($"报警：{alarm.Code} - {alarm.Message}"));

bus.Publish(new AlarmEvent { Id = "1", Code = "E001", Message = "测试" });
// using 结束自动退订；订阅者异常被 EventBus 隔离
```

### 8.8 主题 / 语言切换

```csharp
using AutomationFramework.Core.Enums;
using AutomationFramework.Infrastructure.Services;

IThemeService themes = new ThemeService(configuration);
themes.ChangeTheme(AppTheme.Dark);   // 触发 ThemeChanged，App.ApplyTheme 替换资源字典

ILocalizationService loc = new LocalizationService(configuration);
var ok = loc.GetString("Ok");                 // "确定"（中文）/ "OK"（英文）
var welcome = loc.GetString("Welcome", "张三");
loc.ChangeLanguage(AppLanguage.English);      // 触发 LanguageChanged
```

### 8.9 报警与配方

```csharp
using AutomationFramework.Application.Services;

var alarms = new AlarmService(sink, bus);
await alarms.RaiseAsync("E101", "温度超限", AlarmLevel.Critical, deviceId: "process.sim");
await alarms.AcknowledgeAsync(alarmId, "operator");
await alarms.ClearAsync(alarmId, "operator");

var recipes = new RecipeService(recipeStore, auditLogger, userSession);
var saved = await recipes.SaveAsync(recipe);   // 校验 Id/Name/步骤序号后保存并写审计
var active = await recipes.GetActiveAsync();
```

### 8.10 SECS/GEM 收发（模拟传输）

```csharp
using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Models;

var host = registry.Devices.OfType<ISecsGemHost>().First();
await host.ConnectAsync();
await host.SetControlStateAsync(true);

var request = new SecsMessage { Stream = 1, Function = 1, ReplyExpected = true };
var reply = await host.SendAndWaitReplyAsync(request, TimeSpan.FromSeconds(3));
// 模拟传输下会自动合成 ACK 回复；Body["ACK"] == true
```

### 8.11 E84 搬运（模拟）

```csharp
var e84 = registry.Devices.OfType<IE84Interface>().First();
var signals = await e84.ReadSignalsAsync();
await e84.SetSignalAsync("LoadRequest", true);
await e84.RequestTransferAsync(new E84TransferInfo { PortId = 1, CarrierId = "FOUP-001" });
// E84InterfaceBase.RunTransferAsync 推进 Requested → Preparing → Transferring → Completed
```

### 8.12 插件中注册自定义设备（参照 SamplePlugin）

```csharp
public sealed class MyPlugin : IPlugin
{
    private IPluginContext? _ctx;
    private IDevice? _device;

    public PluginDescriptor Descriptor { get; } = new()
    {
        Id = "my-plugin", Name = "我的插件", Version = "1.0.0"
    };

    public Task InitializeAsync(IPluginContext context, CancellationToken ct = default)
    {
        _ctx = context;
        return Task.CompletedTask;
    }

    public async Task StartAsync(CancellationToken ct = default)
    {
        _device = new MyDevice(new DeviceConfiguration { Id = "plugin.my", Category = DeviceCategory.Generic });
        var r = await _ctx!.Devices.RegisterAsync(_device, ct);
        if (!r.IsSuccess) _ctx.Logger.Log(LogLevel.Warning, r.Message);
    }

    public async Task StopAsync(CancellationToken ct = default)
    {
        if (_device is null) return;
        await _ctx!.Devices.UnregisterAsync(_device.Id, ct);
        await _device.DisposeAsync();
        _device = null;
    }
}
```

配置 `appsettings.json`：

```json
"Plugins": [
  {
    "Id": "my-plugin",
    "Enabled": true,
    "AssemblyPath": "plugins/MyPlugin.dll",
    "TypeName": "MyNamespace.MyPlugin"
  }
]
```

---

## 9. 扩展新设备 / 协议 / 插件的步骤

### 9.1 新增设备（以新相机后端为例）

1. 在 `Core/Enums/DeviceEnums.cs` 的 `CameraBackend` 增加枚举值（如 `MyBrand`）。
2. 在 `Infrastructure/Devices` 新增相机类：继承 `VendorCameraBase`（或 `CameraBase`），实现 `CaptureAsync`、`StartLiveAsync`、`TriggerAsync`，通过 `SetVendorSettings` 写入厂商参数。
3. 在 `CameraFactory.Create(config, backend)` 的 `switch` 增加分支创建你的类。
4. 在 `appsettings.json` 对应设备 `Camera.Backend` 填新枚举值；如需新参数放 `Camera.VendorSettings` 或 `Parameters`。
5. 如需 UI 专用呈现，新增控件 / DataTemplate（见 [05 二次开发指南](05-二次开发指南.md)）。

### 9.2 新增协议（以 PLC 协议为例）

1. 实现 `IPlcClient`：最简单是继承 `PlcClientBase`，重写 `ConnectCoreAsync`、`DisconnectCoreAsync` 与 4 个读写原语（`ReadBitCoreAsync`、`ReadRegistersCoreAsync`、`WriteBitCoreAsync`、`WriteRegistersCoreAsync`）；强类型转换由基类完成。
2. 若协议是文本协议且基于字节通道，可继承 `TextProtocolPlcClientBase`；若是 Modbus 变体，可继承 `ModbusPlcClientBase`。
3. 需要新字节通道时实现 `IDeviceChannel` 并在 `ChannelFactory.Create` 加分支。
4. 在 `CommunicationProtocol` 枚举添加值，并在 `DeviceFactory.CreatePlcDevice` 的 `switch` 增加映射；若用 `Custom` 也可不枚举，直接配置 `Parameters["PlcClient"]="命名空间.类名"`（类名须位于 `AutomationFramework.Infrastructure.Communication` 命名空间）。
5. 增加 xUnit 测试（参照 `SimulatedPlcClientTests`）。

### 9.3 新增工艺 / IO 真实实现

- 当前 `DeviceFactory` 在 `Real` 模式对 Io / Process 返回 `UNSUPPORTED_IO` / `UNSUPPORTED_PROCESS`。实现 `IIoModule` / `IProcessSubsystem` 后，在 `DeviceFactory.CreateDevice` 对应分支加入真实实现创建逻辑，或改为通过插件注册。

### 9.4 新增插件

1. 新建类库项目（参照 `plugins/AutomationFramework.Plugins.Sample/AutomationFramework.Plugins.Sample.csproj`），只引用 Core（+可选 Application），实现 `IPlugin`。
2. `Descriptor` 给出稳定 `Id`；在 `InitializeAsync` 保存 `IPluginContext`，在 `StartAsync` 通过 `context.Devices` / `context.EventBus` / `context.Services` 接入宿主；在 `StopAsync` 注销设备并释放资源。
3. 编译出 DLL，放到宿主可访问路径（配置 `AssemblyPath` 用相对路径时基于 `AppContext.BaseDirectory`）。
4. 在 `appsettings.json` 的 `Plugins[]` 增加条目：`Id`、`Enabled=true`、`AssemblyPath`、可选 `TypeName`（不填则扫描所有 `IPlugin` 实现类）、`Settings` 字典（通过 `IPluginContext.Settings` 读取）。
5. 观察 `PluginStateChanged` 事件与日志（`logs/log-yyyyMMdd.txt`）确认 `Discovered → Initialized → Running`；失败会进入 `Failed` 状态并记录错误码。
6. 加载流程图见 [插件加载流程图](diagrams/plugin-flow.mmd)。
