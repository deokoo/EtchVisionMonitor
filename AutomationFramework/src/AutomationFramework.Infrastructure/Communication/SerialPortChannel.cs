using System.IO.Ports;
using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Results;

namespace AutomationFramework.Infrastructure.Communication;

/// <summary>基于 System.IO.Ports.SerialPort 的串口通道。</summary>
public sealed class SerialPortChannel : IDeviceChannel
{
    private readonly object _sync = new();
    private SerialPort? _port;

    /// <summary>创建串口通道。</summary>
    public SerialPortChannel(ChannelConfiguration configuration)
    {
        Configuration = configuration ?? new ChannelConfiguration();
        Id = string.IsNullOrWhiteSpace(Configuration.PortName)
            ? $"serial-{Guid.NewGuid():N}"
            : Configuration.PortName;
    }

    /// <inheritdoc/>
    public string Id { get; }

    /// <inheritdoc/>
    public CommunicationProtocol Protocol => Configuration.Protocol;

    /// <inheritdoc/>
    public ChannelConfiguration Configuration { get; }

    /// <inheritdoc/>
    public bool IsOpen => _port?.IsOpen == true;

    /// <inheritdoc/>
    public Task<Result> OpenAsync(CancellationToken cancellationToken = default)
    {
        lock (_sync)
        {
            if (IsOpen)
            {
                return Task.FromResult(Result.Ok());
            }

            if (string.IsNullOrWhiteSpace(Configuration.PortName))
            {
                return Task.FromResult(Result.Fail("串口配置缺少 PortName", "MissingPortName"));
            }

            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!Enum.TryParse(Configuration.Parity, ignoreCase: true, out Parity parity))
                {
                    parity = Parity.None;
                }

                if (!Enum.TryParse(Configuration.StopBits, ignoreCase: true, out StopBits stopBits))
                {
                    stopBits = StopBits.One;
                }

                _port = new SerialPort(
                    Configuration.PortName,
                    Configuration.BaudRate,
                    parity,
                    Configuration.DataBits,
                    stopBits)
                {
                    ReadTimeout = (int)Configuration.Timeout.TotalMilliseconds,
                    WriteTimeout = (int)Configuration.Timeout.TotalMilliseconds
                };
                _port.Open();
                return Task.FromResult(Result.Ok());
            }
            catch (Exception ex)
            {
                _port?.Dispose();
                _port = null;
                return Task.FromResult(Result.Fail($"打开串口 {Id} 失败：{ex.Message}", ex.GetType().Name));
            }
        }
    }

    /// <inheritdoc/>
    public Task<Result> CloseAsync(CancellationToken cancellationToken = default)
    {
        lock (_sync)
        {
            try
            {
                if (_port is not null)
                {
                    if (_port.IsOpen)
                    {
                        _port.Close();
                    }

                    _port.Dispose();
                    _port = null;
                }

                return Task.FromResult(Result.Ok());
            }
            catch (Exception ex)
            {
                return Task.FromResult(Result.Fail($"关闭串口失败：{ex.Message}", ex.GetType().Name));
            }
        }
    }

    /// <inheritdoc/>
    public Task<Result<int>> WriteAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
    {
        lock (_sync)
        {
            if (!IsOpen || _port is null)
            {
                return Task.FromResult(Result<int>.Fail("串口尚未打开", "NotOpen"));
            }

            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                byte[] bytes = data.ToArray();
                _port.Write(bytes, 0, bytes.Length);
                return Task.FromResult(Result<int>.Ok(bytes.Length));
            }
            catch (Exception ex)
            {
                return Task.FromResult(Result<int>.Fail($"串口写入失败：{ex.Message}", ex.GetType().Name));
            }
        }
    }

    /// <inheritdoc/>
    public Task<Result<byte[]>> ReadAsync(int count, CancellationToken cancellationToken = default)
    {
        lock (_sync)
        {
            if (!IsOpen || _port is null)
            {
                return Task.FromResult(Result<byte[]>.Fail("串口尚未打开", "NotOpen"));
            }

            if (count <= 0)
            {
                return Task.FromResult(Result<byte[]>.Ok(Array.Empty<byte>()));
            }

            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                var buffer = new byte[count];
                int total = 0;
                while (total < count)
                {
                    int read = _port.Read(buffer, total, count - total);
                    if (read <= 0)
                    {
                        break;
                    }

                    total += read;
                }

                return total > 0
                    ? Task.FromResult(Result<byte[]>.Ok(buffer.AsSpan(0, total).ToArray()))
                    : Task.FromResult(Result<byte[]>.Fail("串口读取超时或未收到数据", "ReadTimeout"));
            }
            catch (Exception ex)
            {
                return Task.FromResult(Result<byte[]>.Fail($"串口读取失败：{ex.Message}", ex.GetType().Name));
            }
        }
    }

    /// <inheritdoc/>
    public async Task<Result<byte[]>> QueryAsync(
        ReadOnlyMemory<byte> request, int expectedCount, CancellationToken cancellationToken = default)
    {
        Result<int> writeResult = await WriteAsync(request, cancellationToken).ConfigureAwait(false);
        if (!writeResult.IsSuccess)
        {
            return Result<byte[]>.Fail(writeResult.Message, writeResult.ErrorCode);
        }

        return await ReadAsync(expectedCount, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync() => await CloseAsync().ConfigureAwait(false);
}
