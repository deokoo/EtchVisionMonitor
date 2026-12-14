using System.Globalization;
using System.Net.Sockets;
using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;
using AutomationFramework.Core.Results;
using AutomationFramework.Core.Services;

namespace AutomationFramework.Infrastructure.Devices;

/// <summary>
/// 基于文本命令协议的运动控制器骨架：命令模板可由配置 Parameters 覆盖，
/// 通过 TCP 发送文本命令；模拟模式下不依赖任何硬件或第三方 SDK。
/// </summary>
public abstract class CommandMotionControllerBase : MotionControllerBase
{
    private readonly SemaphoreSlim _ioLock = new(1, 1);
    private TcpClient? _client;
    private StreamReader? _reader;
    private StreamWriter? _writer;

    /// <summary>构造文本命令运动控制器。</summary>
    protected CommandMotionControllerBase(
        DeviceConfiguration configuration,
        IFrameworkLogger? logger,
        MotionControllerBackend backend)
        : base(configuration, logger, backend)
    {
    }

    /// <summary>获取厂商默认命令模板；{0} 为轴索引，其余参数依命令而定。</summary>
    protected abstract string GetDefaultCommand(string key);

    /// <inheritdoc />
    public override async Task<Result> ConnectAsync(CancellationToken cancellationToken = default)
    {
        if (Mode == DeviceMode.Simulation)
        {
            Log(LogLevel.Information, $"运动控制器 {Id} 使用模拟传输，不建立真实连接");
            return await base.ConnectAsync(cancellationToken).ConfigureAwait(false);
        }

        var host = Configuration.Channel?.Host ?? Configuration.GetParameter("Host");
        var port = Configuration.Channel is { } channel && channel.Port != 0 ? channel.Port : Configuration.GetInt("Port");
        if (string.IsNullOrWhiteSpace(host) || port <= 0)
        {
            return Result.Fail("未配置运动控制器 Host/Port，无法连接", "HOST_MISSING");
        }

        try
        {
            _client = new TcpClient();
            await _client.ConnectAsync(host, port, cancellationToken).ConfigureAwait(false);
            var stream = _client.GetStream();
            _reader = new StreamReader(stream);
            _writer = new StreamWriter(stream) { AutoFlush = true, NewLine = "\n" };
            var result = await base.ConnectAsync(cancellationToken).ConfigureAwait(false);
            if (!result.IsSuccess)
            {
                CloseTransport();
            }
            return result;
        }
        catch (Exception ex) when (ex is SocketException or IOException or OperationCanceledException)
        {
            CloseTransport();
            UpdateStatus(DeviceState.Error, DeviceConnectionState.Fault, false, $"连接失败：{ex.Message}");
            return Result.Fail($"连接运动控制器失败：{ex.Message}", "CONNECT_FAILED");
        }
    }

    /// <inheritdoc />
    public override async Task<Result> DisconnectAsync(CancellationToken cancellationToken = default)
    {
        var result = await base.DisconnectAsync(cancellationToken).ConfigureAwait(false);
        CloseTransport();
        return result;
    }

    /// <inheritdoc />
    public override async ValueTask DisposeAsync()
    {
        CloseTransport();
        _ioLock.Dispose();
        await base.DisposeAsync().ConfigureAwait(false);
    }

    /// <inheritdoc />
    protected override async Task<Result> EnableCoreAsync(int axis, CancellationToken cancellationToken)
    {
        var result = await SendCommandAsync(FormatCommand("Enable", axis), cancellationToken).ConfigureAwait(false);
        return result.IsSuccess ? Result.Ok("使能命令已发送") : result;
    }

    /// <inheritdoc />
    protected override async Task<Result> DisableCoreAsync(int axis, CancellationToken cancellationToken)
    {
        var result = await SendCommandAsync(FormatCommand("Disable", axis), cancellationToken).ConfigureAwait(false);
        return result.IsSuccess ? Result.Ok("掉使能命令已发送") : result;
    }

    /// <inheritdoc />
    protected override async Task<Result> HomeCoreAsync(int axis, CancellationToken cancellationToken)
    {
        var result = await SendCommandAsync(FormatCommand("Home", axis), cancellationToken).ConfigureAwait(false);
        if (!result.IsSuccess)
        {
            return result;
        }

        lock (SyncRoot)
        {
            var runtime = RuntimeStates[axis];
            runtime.Position = 0;
            runtime.Target = 0;
            runtime.Velocity = 0;
            runtime.IsMoving = false;
        }
        return Result.Ok("回零命令已发送");
    }

    /// <inheritdoc />
    protected override async Task<Result> MoveAbsoluteCoreAsync(
        int axis,
        double position,
        MotionProfile? profile,
        CancellationToken cancellationToken)
    {
        var result = await SendCommandAsync(
            FormatCommand("MoveAbsolute", axis, position),
            cancellationToken).ConfigureAwait(false);
        return result.IsSuccess ? Result.Ok("绝对移动命令已发送") : result;
    }

    /// <inheritdoc />
    public override async Task<Result> MoveRelativeAsync(
        int axis,
        double distance,
        MotionProfile? profile = null,
        CancellationToken cancellationToken = default)
    {
        var ready = await EnsureConnectedAsync(cancellationToken).ConfigureAwait(false);
        if (!ready.IsSuccess)
        {
            return ready;
        }

        if (axis < 0 || axis >= Axes.Count)
        {
            return Result.Fail($"无效轴索引：{axis}", "INVALID_AXIS");
        }

        var runtime = RuntimeStates[axis];
        var target = Math.Clamp(
            runtime.Position + distance,
            Axes[axis].SoftLimitMin,
            Axes[axis].SoftLimitMax);
        ApplyProfileForCommand(axis, profile);
        var result = await MoveRelativeCoreAsync(axis, distance, profile, cancellationToken).ConfigureAwait(false);
        if (result.IsSuccess)
        {
            lock (SyncRoot)
            {
                runtime.Target = target;
                runtime.IsMoving = Math.Abs(runtime.Position - target) > 1e-6;
                if (!runtime.IsMoving)
                {
                    runtime.Velocity = 0;
                }
            }
            PublishAxisStatus(axis);
        }
        return result;
    }

    /// <inheritdoc />
    protected override async Task<Result> MoveRelativeCoreAsync(
        int axis,
        double distance,
        MotionProfile? profile,
        CancellationToken cancellationToken)
    {
        var result = await SendCommandAsync(
            FormatCommand("MoveRelative", axis, distance),
            cancellationToken).ConfigureAwait(false);
        return result.IsSuccess ? Result.Ok("相对移动命令已发送") : result;
    }

    /// <inheritdoc />
    protected override async Task<Result> JogCoreAsync(
        int axis,
        MotionDirection direction,
        double velocity,
        CancellationToken cancellationToken)
    {
        var result = await SendCommandAsync(
            FormatCommand("Jog", axis, direction == MotionDirection.Positive ? velocity : -velocity),
            cancellationToken).ConfigureAwait(false);
        return result.IsSuccess ? Result.Ok("点动命令已发送") : result;
    }

    /// <inheritdoc />
    protected override async Task<Result> StopCoreAsync(int axis, CancellationToken cancellationToken)
    {
        var result = await SendCommandAsync(FormatCommand("Stop", axis), cancellationToken).ConfigureAwait(false);
        return result.IsSuccess ? Result.Ok("停止命令已发送") : result;
    }

    /// <inheritdoc />
    protected override async Task<Result> StopAllCoreAsync(CancellationToken cancellationToken)
    {
        var result = await SendCommandAsync(FormatCommand("StopAll"), cancellationToken).ConfigureAwait(false);
        return result.IsSuccess ? Result.Ok("全部停止命令已发送") : result;
    }

    /// <inheritdoc />
    protected override async Task<Result<double>> GetPositionCoreAsync(
        int axis,
        CancellationToken cancellationToken)
    {
        if (Mode == DeviceMode.Simulation)
        {
            return Result<double>.Ok(RuntimeStates[axis].Position, "模拟位置读取成功");
        }

        var result = await SendCommandAsync(
            FormatCommand("GetPosition", axis),
            cancellationToken,
            expectReply: true).ConfigureAwait(false);
        if (!result.IsSuccess)
        {
            return Result<double>.Fail(result.Message, result.ErrorCode);
        }

        var reply = result.Value ?? string.Empty;
        foreach (var token in reply.Split(new[] { ' ', '\t', ',', ';' }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (double.TryParse(token, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
            {
                return Result<double>.Ok(value, "位置读取成功");
            }
        }
        return Result<double>.Fail($"无法从控制器回复解析位置：{reply}", "INVALID_REPLY");
    }

    /// <summary>根据配置覆盖项与厂商默认值格式化命令。</summary>
    protected string FormatCommand(string key, params object[] arguments)
    {
        var template = ReadSetting($"Command.{key}", string.Empty);
        if (string.IsNullOrWhiteSpace(template))
        {
            template = ReadSetting($"Commands.{key}", GetDefaultCommand(key));
        }

        try
        {
            return string.Format(CultureInfo.InvariantCulture, template, arguments);
        }
        catch (FormatException)
        {
            Log(LogLevel.Warning, $"命令模板格式无效：{template}");
            return template;
        }
    }

    /// <summary>对流发送文本命令，并按需读取一行回复。</summary>
    protected async Task<Result<string>> SendCommandAsync(
        string command,
        CancellationToken cancellationToken,
        bool expectReply = false)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return Result<string>.Fail("命令发送已取消", "CANCELLED");
        }

        if (Mode == DeviceMode.Simulation)
        {
            Log(LogLevel.Debug, $"模拟发送命令：{command}");
            return Result<string>.Ok(string.Empty, "模拟命令已执行");
        }

        if (_client is null || !_client.Connected || _writer is null)
        {
            return Result<string>.Fail("运动控制器未连接", "NOT_CONNECTED");
        }

        await _ioLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            await _writer.WriteLineAsync(command.AsMemory(), cancellationToken).ConfigureAwait(false);
            await _writer.FlushAsync(cancellationToken).ConfigureAwait(false);
            if (!expectReply || _reader is null)
            {
                return Result<string>.Ok(string.Empty, "命令已发送");
            }

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var timeoutMs = Math.Max(100, Configuration.Channel?.Timeout.TotalMilliseconds ?? 3000);
            timeout.CancelAfter(TimeSpan.FromMilliseconds(timeoutMs));
            var reply = await _reader.ReadLineAsync(timeout.Token).ConfigureAwait(false);
            return reply is null
                ? Result<string>.Fail("读取控制器回复时连接已关闭", "CONNECTION_CLOSED")
                : Result<string>.Ok(reply, "命令回复已接收");
        }
        catch (OperationCanceledException)
        {
            return Result<string>.Fail("等待控制器回复超时", "TIMEOUT");
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException)
        {
            UpdateStatus(DeviceState.Error, DeviceConnectionState.Fault, false, $"命令通信失败：{ex.Message}");
            return Result<string>.Fail($"命令通信失败：{ex.Message}", "COMMAND_FAILED");
        }
        finally
        {
            _ioLock.Release();
        }
    }

    /// <summary>发送不需要回复的命令。</summary>
    protected async Task<Result> SendCommandAsync(string command, CancellationToken cancellationToken)
    {
        var result = await SendCommandAsync(command, cancellationToken, expectReply: false).ConfigureAwait(false);
        return result.IsSuccess ? Result.Ok(result.Message) : Result.Fail(result.Message, result.ErrorCode);
    }

    /// <summary>将运动曲线参数写入运行时状态，供位置推进使用。</summary>
    protected void ApplyProfileForCommand(int axis, MotionProfile? profile)
    {
        if (profile is null)
        {
            return;
        }

        lock (SyncRoot)
        {
            var runtime = RuntimeStates[axis];
            runtime.CruiseVelocity = Math.Max(0.001, Math.Abs(profile.Velocity));
            runtime.Acceleration = Math.Max(0.001, Math.Abs(profile.Acceleration));
        }
    }

    private void CloseTransport()
    {
        try
        {
            _writer?.Dispose();
            _reader?.Dispose();
            _client?.Dispose();
        }
        catch (Exception ex)
        {
            Log(LogLevel.Warning, $"关闭控制器连接时发生异常：{ex.Message}");
        }
        finally
        {
            _writer = null;
            _reader = null;
            _client = null;
        }
    }
}
