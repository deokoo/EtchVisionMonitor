using System.Net.Sockets;
using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;
using AutomationFramework.Core.Results;
using AutomationFramework.Core.Services;

namespace AutomationFramework.Infrastructure.Devices;

/// <summary>
/// 基于 TCP 文本行的 E84 接口骨架：WS/READ/REQ/ABORT 命令可通过配置覆盖，
/// 同时监听远端 SIG 行更新本地信号快照。
/// </summary>
public sealed class TcpE84Interface : E84InterfaceBase
{
    private readonly SemaphoreSlim _ioLock = new(1, 1);
    private TcpClient? _client;
    private StreamReader? _reader;
    private StreamWriter? _writer;
    private CancellationTokenSource? _receiveCts;
    private Task? _receiveTask;

    /// <summary>构造 TCP E84 接口。</summary>
    public TcpE84Interface(DeviceConfiguration configuration, IFrameworkLogger? logger = null)
        : base(configuration, logger)
    {
    }

    /// <inheritdoc />
    public override async Task<Result> ConnectAsync(CancellationToken cancellationToken = default)
    {
        if (Mode == DeviceMode.Simulation)
        {
            return await base.ConnectAsync(cancellationToken).ConfigureAwait(false);
        }

        var host = Configuration.Channel?.Host ?? Configuration.GetParameter("Host");
        var port = Configuration.Channel is { } channel && channel.Port != 0 ? channel.Port : Configuration.GetInt("Port");
        if (string.IsNullOrWhiteSpace(host) || port <= 0)
        {
            return Result.Fail("未配置 E84 Host/Port，无法连接", "HOST_MISSING");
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
                return result;
            }

            StartReceiveLoop();
            return Result.Ok("E84 TCP 连接已建立");
        }
        catch (Exception ex) when (ex is SocketException or IOException or OperationCanceledException)
        {
            CloseTransport();
            UpdateStatus(DeviceState.Error, DeviceConnectionState.Fault, false, $"E84 连接失败：{ex.Message}");
            return Result.Fail($"E84 连接失败：{ex.Message}", "CONNECT_FAILED");
        }
    }

    /// <inheritdoc />
    public override async Task<Result> DisconnectAsync(CancellationToken cancellationToken = default)
    {
        await StopReceiveLoopAsync().ConfigureAwait(false);
        var result = await base.DisconnectAsync(cancellationToken).ConfigureAwait(false);
        CloseTransport();
        return result;
    }

    /// <inheritdoc />
    public override async ValueTask DisposeAsync()
    {
        await StopReceiveLoopAsync().ConfigureAwait(false);
        CloseTransport();
        _ioLock.Dispose();
        await base.DisposeAsync().ConfigureAwait(false);
    }

    /// <inheritdoc />
    protected override async Task<Result<E84SignalSet>> ReadSignalsCoreAsync(CancellationToken cancellationToken)
    {
        if (Mode == DeviceMode.Simulation)
        {
            return Result<E84SignalSet>.Ok(SnapshotSignals());
        }

        var result = await SendAsync(ResolveCommand("Read", "READ"), cancellationToken, expectReply: true)
            .ConfigureAwait(false);
        if (!result.IsSuccess)
        {
            return Result<E84SignalSet>.Fail(result.Message, result.ErrorCode);
        }

        var tokens = (result.Value ?? string.Empty)
            .Split(new[] { ' ', '\t', ',' }, StringSplitOptions.RemoveEmptyEntries);
        if (tokens.Length < SignalNames.Length)
        {
            return Result<E84SignalSet>.Fail("E84 信号回复字段不足", "INVALID_REPLY");
        }

        var signals = new E84SignalSet();
        for (var i = 0; i < SignalNames.Length; i++)
        {
            signals = WithSignal(signals, SignalNames[i], tokens[i] == "1" || tokens[i].Equals("true", StringComparison.OrdinalIgnoreCase));
        }
        return Result<E84SignalSet>.Ok(signals, "E84 信号读取成功");
    }

    /// <inheritdoc />
    protected override async Task<Result> WriteSignalsCoreAsync(
        E84SignalSet signals,
        CancellationToken cancellationToken)
    {
        var command = string.Join(";", SignalNames.Select(name => $"{name}={(GetSignal(signals, name) ? 1 : 0)}"));
        return await SendAsync($"{ResolveCommand("Write", "WS")} {command}", cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    protected override async Task<Result> SetSignalCoreAsync(
        string signalName,
        bool value,
        CancellationToken cancellationToken) =>
        await SendAsync(
            $"{ResolveCommand("Write", "WS")} {signalName} {(value ? 1 : 0)}",
            cancellationToken).ConfigureAwait(false);

    /// <inheritdoc />
    protected override async Task<Result> RequestTransferCoreAsync(
        E84TransferInfo transfer,
        CancellationToken cancellationToken) =>
        await SendAsync(
            $"{ResolveCommand("Request", "REQ")} {transfer.PortId} {transfer.CarrierId}",
            cancellationToken).ConfigureAwait(false);

    /// <inheritdoc />
    protected override async Task<Result> AbortTransferCoreAsync(
        int portId,
        CancellationToken cancellationToken) =>
        await SendAsync($"{ResolveCommand("Abort", "ABORT")} {portId}", cancellationToken).ConfigureAwait(false);

    private string ResolveCommand(string key, string defaultValue) =>
        Configuration.GetParameter($"Command.{key}", Configuration.GetParameter($"Commands.{key}", defaultValue));

    private async Task<Result<string>> SendAsync(
        string command,
        CancellationToken cancellationToken,
        bool expectReply = false)
    {
        if (Mode == DeviceMode.Simulation)
        {
            Log(LogLevel.Debug, $"模拟发送 E84 命令：{command}");
            return Result<string>.Ok(string.Empty, "命令已模拟执行");
        }

        if (_writer is null)
        {
            return Result<string>.Fail("E84 TCP 连接不可用", "NOT_CONNECTED");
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
            timeout.CancelAfter(TimeSpan.FromMilliseconds(Math.Max(100, Configuration.Channel?.Timeout.TotalMilliseconds ?? 3000)));
            var reply = await _reader.ReadLineAsync(timeout.Token).ConfigureAwait(false);
            return reply is null
                ? Result<string>.Fail("读取 E84 回复时连接已关闭", "CONNECTION_CLOSED")
                : Result<string>.Ok(reply, "回复已接收");
        }
        catch (OperationCanceledException)
        {
            return Result<string>.Fail("等待 E84 回复超时", "TIMEOUT");
        }
        catch (Exception ex) when (ex is IOException or ObjectDisposedException or InvalidOperationException)
        {
            return Result<string>.Fail($"E84 命令通信失败：{ex.Message}", "COMMAND_FAILED");
        }
        finally
        {
            _ioLock.Release();
        }
    }

    private void StartReceiveLoop()
    {
        if (_reader is null || _receiveTask is { IsCompleted: false })
        {
            return;
        }

        _receiveCts = new CancellationTokenSource();
        var token = _receiveCts.Token;
        var reader = _reader;
        _receiveTask = Task.Run(async () =>
        {
            try
            {
                while (!token.IsCancellationRequested)
                {
                    var line = await reader.ReadLineAsync(token).ConfigureAwait(false);
                    if (line is null)
                    {
                        break;
                    }

                    var parts = line.Split(new[] { ' ', '\t', '=' }, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length >= 3 &&
                        parts[0].Equals("SIG", StringComparison.OrdinalIgnoreCase) &&
                        SignalNames.Contains(parts[1], StringComparer.OrdinalIgnoreCase))
                    {
                        ApplyLocalSignal(parts[1], parts[2] == "1" || parts[2].Equals("true", StringComparison.OrdinalIgnoreCase));
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // 正常停止。
            }
            catch (Exception ex)
            {
                Log(LogLevel.Warning, $"E84 接收循环异常：{ex.Message}");
            }
        }, token);
    }

    private async Task StopReceiveLoopAsync()
    {
        var cts = _receiveCts;
        var task = _receiveTask;
        _receiveCts = null;
        _receiveTask = null;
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
                Log(LogLevel.Warning, $"停止 E84 接收循环时发生异常：{ex.Message}");
            }
        }

        cts.Dispose();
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
            Log(LogLevel.Warning, $"关闭 E84 连接时发生异常：{ex.Message}");
        }
        finally
        {
            _writer = null;
            _reader = null;
            _client = null;
        }
    }
}
