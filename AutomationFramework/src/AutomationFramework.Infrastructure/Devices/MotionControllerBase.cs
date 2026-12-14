using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;
using AutomationFramework.Core.Results;
using AutomationFramework.Core.Services;

namespace AutomationFramework.Infrastructure.Devices;

/// <summary>
/// 运动控制器公共基类，负责轴配置、命令校验、状态轮询与轴状态事件。
/// </summary>
public abstract class MotionControllerBase : DeviceBase, IMotionController
{
    private readonly object _sync = new();
    private readonly AxisConfiguration[] _axes;
    private readonly AxisRuntimeState[] _runtimes;
    private CancellationTokenSource? _stateLoopCts;
    private Task? _stateLoopTask;
    private bool _anyMoving;

    /// <summary>
    /// 构造运动控制器基类。
    /// </summary>
    protected MotionControllerBase(
        DeviceConfiguration configuration,
        IFrameworkLogger? logger,
        MotionControllerBackend backend)
        : base(configuration, logger)
    {
        Backend = backend;
        var motion = configuration.Motion ?? new MotionConfiguration();
        var axisCount = Math.Clamp(motion.AxisCount, 1, 32);
        _axes = new AxisConfiguration[axisCount];
        _runtimes = new AxisRuntimeState[axisCount];

        for (var i = 0; i < axisCount; i++)
        {
            var min = ReadSetting($"Axis{i}.SoftLimitMin", -1000d);
            var max = ReadSetting($"Axis{i}.SoftLimitMax", 1000d);
            if (max <= min)
            {
                max = min + 1;
            }

            var name = ReadSetting($"Axis{i}.Name", $"Axis{i}");
            var axisType = Enum.TryParse<AxisType>(ReadSetting($"Axis{i}.Type", nameof(AxisType.Linear)), true, out var parsedType)
                ? parsedType
                : AxisType.Linear;
            _axes[i] = new AxisConfiguration
            {
                Index = i,
                Name = name,
                Type = axisType,
                SoftLimitMin = min,
                SoftLimitMax = max,
                MaxVelocity = Math.Max(0.001, ReadSetting($"Axis{i}.MaxVelocity", 100d)),
                Acceleration = Math.Max(0.001, ReadSetting($"Axis{i}.Acceleration", 500d)),
                Deceleration = Math.Max(0.001, ReadSetting($"Axis{i}.Deceleration", 500d)),
                HomingVelocity = Math.Max(0.001, ReadSetting($"Axis{i}.HomingVelocity", 10d)),
                Unit = ReadSetting($"Axis{i}.Unit", "mm")
            };
            _runtimes[i] = new AxisRuntimeState
            {
                Index = i,
                Name = name,
                Position = Math.Clamp(ReadSetting($"Axis{i}.HomePosition", 0d), min, max),
                Target = Math.Clamp(ReadSetting($"Axis{i}.HomePosition", 0d), min, max),
                CruiseVelocity = Math.Max(0.001, ReadSetting($"Axis{i}.MaxVelocity", 100d)),
                Acceleration = Math.Max(0.001, ReadSetting($"Axis{i}.Acceleration", 500d))
            };
            _runtimes[i].Target = _runtimes[i].Position;
        }
    }

    /// <summary>运行时的可变轴状态。</summary>
    protected sealed class AxisRuntimeState
    {
        /// <summary>轴索引。</summary>
        public int Index { get; init; }

        /// <summary>轴名称。</summary>
        public string Name { get; init; } = string.Empty;

        /// <summary>当前位置。</summary>
        public double Position { get; set; }

        /// <summary>目标位置。</summary>
        public double Target { get; set; }

        /// <summary>当前速度，带方向符号。</summary>
        public double Velocity { get; set; }

        /// <summary>巡航速度。</summary>
        public double CruiseVelocity { get; set; }

        /// <summary>加速度。</summary>
        public double Acceleration { get; set; }

        /// <summary>是否使能。</summary>
        public bool IsEnabled { get; set; }

        /// <summary>是否已回零。</summary>
        public bool IsHomed { get; set; }

        /// <summary>是否正在运动。</summary>
        public bool IsMoving { get; set; }

        /// <summary>是否处于报警状态。</summary>
        public bool IsAlarm { get; set; }

        /// <summary>错误码。</summary>
        public string ErrorCode { get; set; } = string.Empty;
    }

    /// <inheritdoc />
    public MotionControllerBackend Backend { get; }

    /// <inheritdoc />
    public IReadOnlyList<AxisConfiguration> Axes => _axes;

    /// <inheritdoc />
    public event EventHandler<AxisStatusChangedEventArgs>? AxisStatusChanged;

    /// <summary>获取状态同步锁。</summary>
    protected object SyncRoot => _sync;

    /// <summary>获取运行时轴状态数组。</summary>
    protected AxisRuntimeState[] RuntimeStates => _runtimes;

    /// <summary>运动控制器状态明细：后端、轴数量及各轴的实时位置、速度与状态。</summary>
    protected override IReadOnlyDictionary<string, string?> BuildStatusDetails()
    {
        var details = new Dictionary<string, string?>(base.BuildStatusDetails())
        {
            ["Backend"] = Backend.ToString(),
            ["AxisCount"] = _axes.Length.ToString(System.Globalization.CultureInfo.InvariantCulture)
        };

        lock (_sync)
        {
            for (var i = 0; i < _axes.Length; i++)
            {
                var axis = _axes[i];
                var runtime = _runtimes[i];
                var state = runtime.IsAlarm
                    ? "Alarm"
                    : runtime.IsMoving
                        ? "Moving"
                        : runtime.IsEnabled
                            ? runtime.IsHomed ? "Standstill" : "NotHomed"
                            : "Disabled";
                var position = runtime.Position.ToString("F3", System.Globalization.CultureInfo.InvariantCulture);
                var velocity = runtime.Velocity.ToString("F2", System.Globalization.CultureInfo.InvariantCulture);
                details[axis.Name] = $"{position} {axis.Unit} | {velocity} {axis.Unit}/s | {state}";
            }
        }

        return details;
    }
    /// <inheritdoc />
    public override async Task<Result> ConnectAsync(CancellationToken cancellationToken = default)
    {
        var result = await base.ConnectAsync(cancellationToken).ConfigureAwait(false);
        if (result.IsSuccess)
        {
            StartStateLoop();
        }

        return result;
    }

    /// <inheritdoc />
    public override async Task<Result> DisconnectAsync(CancellationToken cancellationToken = default)
    {
        await StopAllAsync(cancellationToken).ConfigureAwait(false);
        await StopStateLoopAsync().ConfigureAwait(false);
        return await base.DisconnectAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public override async ValueTask DisposeAsync()
    {
        await StopStateLoopAsync().ConfigureAwait(false);
        await base.DisposeAsync().ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<Result> EnableAsync(int axis, CancellationToken cancellationToken = default)
    {
        var ready = await EnsureConnectedAsync(cancellationToken).ConfigureAwait(false);
        var validation = Combine(ready, ValidateAxis(axis));
        if (!validation.IsSuccess)
        {
            return validation;
        }

        var result = await EnableCoreAsync(axis, cancellationToken).ConfigureAwait(false);
        if (result.IsSuccess)
        {
            lock (_sync)
            {
                _runtimes[axis].IsEnabled = true;
            }
            PublishAxisStatus(axis);
        }
        return result;
    }

    /// <inheritdoc />
    public async Task<Result> DisableAsync(int axis, CancellationToken cancellationToken = default)
    {
        var ready = await EnsureConnectedAsync(cancellationToken).ConfigureAwait(false);
        var validation = Combine(ready, ValidateAxis(axis));
        if (!validation.IsSuccess)
        {
            return validation;
        }

        var result = await DisableCoreAsync(axis, cancellationToken).ConfigureAwait(false);
        if (result.IsSuccess)
        {
            lock (_sync)
            {
                var runtime = _runtimes[axis];
                runtime.IsEnabled = false;
                runtime.IsMoving = false;
                runtime.Velocity = 0;
                runtime.Target = runtime.Position;
            }
            PublishAxisStatus(axis);
        }
        return result;
    }

    /// <inheritdoc />
    public async Task<Result> HomeAsync(int axis, CancellationToken cancellationToken = default)
    {
        var ready = await EnsureConnectedAsync(cancellationToken).ConfigureAwait(false);
        var validation = Combine(ready, ValidateAxis(axis));
        if (!validation.IsSuccess)
        {
            return validation;
        }

        var runtime = _runtimes[axis];
        var homePosition = runtime.Position;
        lock (_sync)
        {
            runtime.IsMoving = true;
            runtime.Target = Math.Clamp(homePosition, _axes[axis].SoftLimitMin, _axes[axis].SoftLimitMax);
            runtime.CruiseVelocity = _axes[axis].HomingVelocity;
        }

        var result = await HomeCoreAsync(axis, cancellationToken).ConfigureAwait(false);
        if (result.IsSuccess)
        {
            lock (_sync)
            {
                runtime.IsHomed = true;
                runtime.IsAlarm = false;
                runtime.ErrorCode = string.Empty;
            }
            PublishAxisStatus(axis);
        }
        else
        {
            lock (_sync)
            {
                runtime.IsMoving = false;
                runtime.Velocity = 0;
                runtime.Target = runtime.Position;
            }
        }

        return result;
    }

    /// <inheritdoc />
    public async Task<Result> MoveAbsoluteAsync(
        int axis,
        double position,
        MotionProfile? profile = null,
        CancellationToken cancellationToken = default)
    {
        var ready = await EnsureConnectedAsync(cancellationToken).ConfigureAwait(false);
        var validation = Combine(ready, ValidateAxis(axis));
        if (!validation.IsSuccess)
        {
            return validation;
        }

        if (double.IsNaN(position) || double.IsInfinity(position))
        {
            return Result.Fail("目标位置无效", "INVALID_POSITION");
        }

        var target = Math.Clamp(position, _axes[axis].SoftLimitMin, _axes[axis].SoftLimitMax);
        ApplyProfile(axis, profile);
        var result = await MoveAbsoluteCoreAsync(axis, target, profile, cancellationToken).ConfigureAwait(false);
        if (result.IsSuccess)
        {
            SetMoveTarget(axis, target);
        }
        return result;
    }

    /// <inheritdoc />
    public virtual async Task<Result> MoveRelativeAsync(
        int axis,
        double distance,
        MotionProfile? profile = null,
        CancellationToken cancellationToken = default)
    {
        var ready = await EnsureConnectedAsync(cancellationToken).ConfigureAwait(false);
        var validation = Combine(ready, ValidateAxis(axis));
        if (!validation.IsSuccess)
        {
            return validation;
        }

        var position = _runtimes[axis].Position;
        return await MoveAbsoluteAsync(axis, position + distance, profile, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public async Task<Result> JogAsync(
        int axis,
        MotionDirection direction,
        double velocity,
        CancellationToken cancellationToken = default)
    {
        var ready = await EnsureConnectedAsync(cancellationToken).ConfigureAwait(false);
        var validation = Combine(ready, ValidateAxis(axis));
        if (!validation.IsSuccess)
        {
            return validation;
        }

        if (velocity <= 0 || double.IsNaN(velocity) || double.IsInfinity(velocity))
        {
            return Result.Fail("点动速度必须为正数", "INVALID_VELOCITY");
        }

        var config = _axes[axis];
        ApplyProfile(axis, new MotionProfile
        {
            Velocity = velocity,
            Acceleration = config.Acceleration,
            Deceleration = config.Deceleration
        });
        var target = direction == MotionDirection.Positive ? config.SoftLimitMax : config.SoftLimitMin;
        var result = await JogCoreAsync(axis, direction, velocity, cancellationToken).ConfigureAwait(false);
        if (result.IsSuccess)
        {
            SetMoveTarget(axis, target);
        }
        return result;
    }

    /// <inheritdoc />
    public async Task<Result> StopAsync(int axis, CancellationToken cancellationToken = default)
    {
        var ready = await EnsureConnectedAsync(cancellationToken).ConfigureAwait(false);
        var validation = Combine(ready, ValidateAxis(axis));
        if (!validation.IsSuccess)
        {
            return validation;
        }

        var result = await StopCoreAsync(axis, cancellationToken).ConfigureAwait(false);
        if (result.IsSuccess)
        {
            lock (_sync)
            {
                var runtime = _runtimes[axis];
                runtime.IsMoving = false;
                runtime.Velocity = 0;
                runtime.Target = runtime.Position;
            }
            PublishAxisStatus(axis);
        }
        return result;
    }

    /// <inheritdoc />
    public virtual async Task<Result> StopAllAsync(CancellationToken cancellationToken = default)
    {
        if (ConnectionState != DeviceConnectionState.Connected)
        {
            return Result.Ok("控制器未连接，无需停止");
        }

        var result = await StopAllCoreAsync(cancellationToken).ConfigureAwait(false);
        if (result.IsSuccess)
        {
            lock (_sync)
            {
                foreach (var runtime in _runtimes)
                {
                    runtime.IsMoving = false;
                    runtime.Velocity = 0;
                    runtime.Target = runtime.Position;
                }
            }
            for (var i = 0; i < _runtimes.Length; i++)
            {
                PublishAxisStatus(i);
            }
            UpdateDeviceMotionState(false);
        }
        return result;
    }

    /// <inheritdoc />
    public async Task<Result<double>> GetPositionAsync(int axis, CancellationToken cancellationToken = default)
    {
        var ready = await EnsureConnectedAsync(cancellationToken).ConfigureAwait(false);
        var validation = Combine(ready, ValidateAxis(axis));
        if (!validation.IsSuccess)
        {
            return Result<double>.Fail(validation.Message, validation.ErrorCode);
        }

        var result = await GetPositionCoreAsync(axis, cancellationToken).ConfigureAwait(false);
        if (result.IsSuccess)
        {
            lock (_sync)
            {
                var runtime = _runtimes[axis];
                if (!runtime.IsMoving && !double.IsNaN(result.Value) && !double.IsInfinity(result.Value))
                {
                    runtime.Position = Math.Clamp(result.Value, _axes[axis].SoftLimitMin, _axes[axis].SoftLimitMax);
                    runtime.Target = runtime.Position;
                }
            }
        }
        return result;
    }

    /// <inheritdoc />
    public Task<Result<AxisStatus>> GetAxisStatusAsync(int axis, CancellationToken cancellationToken = default)
    {
        var validation = ValidateAxis(axis);
        if (!validation.IsSuccess)
        {
            return Task.FromResult(Result<AxisStatus>.Fail(validation.Message, validation.ErrorCode));
        }

        lock (_sync)
        {
            return Task.FromResult(Result<AxisStatus>.Ok(CreateAxisStatus(_runtimes[axis])));
        }
    }

    /// <inheritdoc />
    public Task<Result<IReadOnlyList<AxisStatus>>> GetAllAxisStatusAsync(CancellationToken cancellationToken = default)
    {
        var statuses = new AxisStatus[_runtimes.Length];
        lock (_sync)
        {
            for (var i = 0; i < _runtimes.Length; i++)
            {
                statuses[i] = CreateAxisStatus(_runtimes[i]);
            }
        }
        return Task.FromResult(Result<IReadOnlyList<AxisStatus>>.Ok(statuses));
    }

    /// <summary>使能与上电相关的厂商命令。</summary>
    protected virtual Task<Result> EnableCoreAsync(int axis, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok("轴已使能"));

    /// <summary>掉使能相关的厂商命令。</summary>
    protected virtual Task<Result> DisableCoreAsync(int axis, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok("轴已掉使能"));

    /// <summary>回零相关的厂商命令。</summary>
    protected virtual Task<Result> HomeCoreAsync(int axis, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok("回零命令已发送"));

    /// <summary>绝对移动相关的厂商命令。</summary>
    protected virtual Task<Result> MoveAbsoluteCoreAsync(
        int axis,
        double position,
        MotionProfile? profile,
        CancellationToken cancellationToken) => Task.FromResult(Result.Ok("绝对移动命令已发送"));

    /// <summary>相对移动相关的厂商命令。</summary>
    protected virtual Task<Result> MoveRelativeCoreAsync(
        int axis,
        double distance,
        MotionProfile? profile,
        CancellationToken cancellationToken) => Task.FromResult(Result.Ok("相对移动命令已发送"));

    /// <summary>点动相关的厂商命令。</summary>
    protected virtual Task<Result> JogCoreAsync(
        int axis,
        MotionDirection direction,
        double velocity,
        CancellationToken cancellationToken) => Task.FromResult(Result.Ok("点动命令已发送"));

    /// <summary>单轴停止相关的厂商命令。</summary>
    protected virtual Task<Result> StopCoreAsync(int axis, CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok("停止命令已发送"));

    /// <summary>全轴停止相关的厂商命令。</summary>
    protected virtual Task<Result> StopAllCoreAsync(CancellationToken cancellationToken) =>
        Task.FromResult(Result.Ok("全部停止命令已发送"));

    /// <summary>读取位置的厂商命令。</summary>
    protected virtual Task<Result<double>> GetPositionCoreAsync(int axis, CancellationToken cancellationToken) =>
        Task.FromResult(Result<double>.Ok(_runtimes[axis].Position));

    /// <summary>
    /// 计算一个轮询周期内轴应移动的距离。模拟控制器可重写以加入加减速曲线。
    /// </summary>
    protected virtual double ComputeStep(AxisRuntimeState runtime, double remaining, double elapsedSeconds)
    {
        var speed = Math.Abs(runtime.Velocity) > 0 ? Math.Abs(runtime.Velocity) : runtime.CruiseVelocity;
        return Math.Sign(remaining) * Math.Min(Math.Abs(remaining), speed * elapsedSeconds);
    }

    /// <summary>触发单轴状态变化事件。</summary>
    protected void PublishAxisStatus(int axis)
    {
        AxisStatus status;
        lock (_sync)
        {
            status = CreateAxisStatus(_runtimes[axis]);
        }
        AxisStatusChanged?.Invoke(this, new AxisStatusChangedEventArgs { Status = status });
    }

    /// <summary>读取配置中的轴参数，优先 Parameters，其次 Motion.VendorSettings。</summary>
    protected string ReadSetting(string key, string defaultValue)
    {
        if (Configuration.Parameters.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value))
        {
            return value;
        }

        if (Configuration.Motion?.VendorSettings.TryGetValue(key, out value) == true && !string.IsNullOrWhiteSpace(value))
        {
            return value;
        }

        return defaultValue;
    }

    /// <summary>读取配置中的浮点轴参数。</summary>
    protected double ReadSetting(string key, double defaultValue) =>
        double.TryParse(ReadSetting(key, defaultValue.ToString(System.Globalization.CultureInfo.InvariantCulture)),
            System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture,
            out var value)
            ? value
            : defaultValue;

    /// <summary>确保控制器已连接；模拟模式可直接自动连接。</summary>
    protected async Task<Result> EnsureConnectedAsync(CancellationToken cancellationToken)
    {
        if (ConnectionState == DeviceConnectionState.Connected)
        {
            return Result.Ok();
        }

        if (Mode != DeviceMode.Simulation || ConnectionState == DeviceConnectionState.Fault)
        {
            return Result.Fail("运动控制器未连接", "NOT_CONNECTED");
        }

        return await ConnectAsync(cancellationToken).ConfigureAwait(false);
    }

    private void ApplyProfile(int axis, MotionProfile? profile)
    {
        if (profile is null)
        {
            return;
        }

        lock (_sync)
        {
            var runtime = _runtimes[axis];
            runtime.CruiseVelocity = Math.Max(0.001, Math.Abs(profile.Velocity));
            runtime.Acceleration = Math.Max(0.001, Math.Abs(profile.Acceleration));
        }
    }

    private void SetMoveTarget(int axis, double target)
    {
        lock (_sync)
        {
            var runtime = _runtimes[axis];
            runtime.Target = target;
            runtime.IsMoving = Math.Abs(runtime.Position - target) > 1e-6;
            if (!runtime.IsMoving)
            {
                runtime.Velocity = 0;
            }
        }
        PublishAxisStatus(axis);
    }

    private Result ValidateAxis(int axis) =>
        axis >= 0 && axis < _runtimes.Length
            ? Result.Ok()
            : Result.Fail($"轴索引 {axis} 超出范围（0-{_runtimes.Length - 1}）", "INVALID_AXIS");

    private static Result Combine(Result first, Result second) =>
        !first.IsSuccess ? first : second;

    private static AxisStatus CreateAxisStatus(AxisRuntimeState runtime) => new()
    {
        Index = runtime.Index,
        Name = runtime.Name,
        Position = runtime.Position,
        Velocity = runtime.Velocity,
        IsEnabled = runtime.IsEnabled,
        IsMoving = runtime.IsMoving,
        IsHomed = runtime.IsHomed,
        IsAlarm = runtime.IsAlarm,
        ErrorCode = runtime.ErrorCode,
        Timestamp = DateTimeOffset.Now
    };

    private void StartStateLoop()
    {
        if (_stateLoopTask is { IsCompleted: false })
        {
            return;
        }

        _stateLoopCts = new CancellationTokenSource();
        var token = _stateLoopCts.Token;
        var intervalMs = Math.Clamp(Configuration.Motion?.PollingIntervalMs ?? 50, 10, 1000);
        _stateLoopTask = Task.Run(async () =>
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(intervalMs));
            var previous = DateTimeOffset.UtcNow;
            try
            {
                while (!token.IsCancellationRequested &&
                       await timer.WaitForNextTickAsync(token).ConfigureAwait(false))
                {
                    var now = DateTimeOffset.UtcNow;
                    await UpdateStateAsync(now - previous, token).ConfigureAwait(false);
                    previous = now;
                }
            }
            catch (OperationCanceledException)
            {
                // 正常停止。
            }
            catch (Exception ex)
            {
                Log(LogLevel.Error, $"运动控制器 {Id} 状态刷新异常", ex);
                UpdateStatus(DeviceState.Error, isHealthy: false, message: "状态刷新异常");
            }
        }, token);
    }

    private async Task StopStateLoopAsync()
    {
        var cts = _stateLoopCts;
        var task = _stateLoopTask;
        _stateLoopCts = null;
        _stateLoopTask = null;
        if (cts is null)
        {
            return;
        }

        try
        {
            cts.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // 已释放，忽略。
        }

        if (task is not null)
        {
            try
            {
                await task.ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Log(LogLevel.Warning, $"运动控制器 {Id} 停止状态刷新时发生异常", ex);
            }
        }

        cts.Dispose();
    }

    /// <summary>周期性推进轴位置并发布变化事件。</summary>
    protected virtual Task UpdateStateAsync(TimeSpan elapsed, CancellationToken cancellationToken)
    {
        var elapsedSeconds = Math.Clamp(elapsed.TotalSeconds, 0, 0.25);
        if (elapsedSeconds <= 0)
        {
            return Task.CompletedTask;
        }

        var changed = new List<int>();
        lock (_sync)
        {
            for (var i = 0; i < _runtimes.Length; i++)
            {
                var runtime = _runtimes[i];
                if (!runtime.IsMoving)
                {
                    continue;
                }

                var remaining = runtime.Target - runtime.Position;
                if (Math.Abs(remaining) < 1e-9)
                {
                    runtime.Position = runtime.Target;
                    runtime.Velocity = 0;
                    runtime.IsMoving = false;
                    changed.Add(i);
                    continue;
                }

                var step = ComputeStep(runtime, remaining, elapsedSeconds);
                if (Math.Abs(step) >= Math.Abs(remaining) - 1e-9)
                {
                    runtime.Position = runtime.Target;
                    runtime.Velocity = 0;
                    runtime.IsMoving = false;
                }
                else
                {
                    runtime.Position += step;
                    runtime.Velocity = step / elapsedSeconds;
                }
                changed.Add(i);
            }
        }

        foreach (var index in changed)
        {
            PublishAxisStatus(index);
        }

        UpdateDeviceMotionState(changed.Count > 0 && _runtimes.Any(runtime => runtime.IsMoving));
        return Task.CompletedTask;
    }

    private void UpdateDeviceMotionState(bool anyMoving)
    {
        if (_anyMoving == anyMoving)
        {
            return;
        }

        _anyMoving = anyMoving;
        UpdateStatus(
            anyMoving ? DeviceState.Running : DeviceState.Idle,
            message: anyMoving ? "轴正在运动" : "全部轴已停止");
    }
}
