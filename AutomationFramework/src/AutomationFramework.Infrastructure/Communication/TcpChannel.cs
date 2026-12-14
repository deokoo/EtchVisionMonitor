using System.Net.Sockets;
using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Results;

namespace AutomationFramework.Infrastructure.Communication;

/// <summary>基于 TcpClient / NetworkStream 的 TCP 通道。</summary>
public sealed class TcpChannel : IDeviceChannel
{
    private readonly object _sync = new();
    private TcpClient? _client;
    private NetworkStream? _stream;

    /// <summary>创建 TCP 通道。</summary>
    public TcpChannel(ChannelConfiguration configuration)
    {
        Configuration = configuration ?? new ChannelConfiguration();
        Id = string.IsNullOrWhiteSpace(Configuration.Host)
            ? $"tcp-{Guid.NewGuid():N}"
            : $"{Configuration.Host}:{Configuration.Port}";
    }

    /// <inheritdoc/>
    public string Id { get; }

    /// <inheritdoc/>
    public CommunicationProtocol Protocol => Configuration.Protocol;

    /// <inheritdoc/>
    public ChannelConfiguration Configuration { get; }

    /// <inheritdoc/>
    public bool IsOpen => _client?.Connected == true && _stream is not null;

    /// <inheritdoc/>
    public async Task<Result> OpenAsync(CancellationToken cancellationToken = default)
    {
        lock (_sync)
        {
            if (IsOpen)
            {
                return Result.Ok();
            }

            if (string.IsNullOrWhiteSpace(Configuration.Host) || Configuration.Port <= 0)
            {
                return Result.Fail("TCP 配置缺少有效的 Host/Port", "MissingEndpoint");
            }
        }

        try
        {
            TcpClient client = new();
            client.ReceiveTimeout = (int)Configuration.Timeout.TotalMilliseconds;
            client.SendTimeout = (int)Configuration.Timeout.TotalMilliseconds;
            await client.ConnectAsync(Configuration.Host!, Configuration.Port, cancellationToken)
                .AsTask().WaitAsync(Configuration.Timeout, cancellationToken).ConfigureAwait(false);
            NetworkStream stream = client.GetStream();

            lock (_sync)
            {
                _client = client;
                _stream = stream;
            }

            return Result.Ok();
        }
        catch (Exception ex)
        {
            return Result.Fail($"连接 TCP {Id} 失败：{ex.Message}", ex.GetType().Name);
        }
    }

    /// <inheritdoc/>
    public Task<Result> CloseAsync(CancellationToken cancellationToken = default)
    {
        lock (_sync)
        {
            try
            {
                _stream?.Dispose();
                _client?.Dispose();
                _stream = null;
                _client = null;
                return Task.FromResult(Result.Ok());
            }
            catch (Exception ex)
            {
                return Task.FromResult(Result.Fail($"关闭 TCP 通道失败：{ex.Message}", ex.GetType().Name));
            }
        }
    }

    /// <inheritdoc/>
    public async Task<Result<int>> WriteAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
    {
        NetworkStream? stream;
        lock (_sync)
        {
            stream = _stream;
        }

        if (stream is null)
        {
            return Result<int>.Fail("TCP 通道尚未打开", "NotOpen");
        }

        try
        {
            await stream.WriteAsync(data, cancellationToken).AsTask()
                .WaitAsync(Configuration.Timeout, cancellationToken).ConfigureAwait(false);
            return Result<int>.Ok(data.Length);
        }
        catch (Exception ex)
        {
            return Result<int>.Fail($"TCP 写入失败：{ex.Message}", ex.GetType().Name);
        }
    }

    /// <inheritdoc/>
    public async Task<Result<byte[]>> ReadAsync(int count, CancellationToken cancellationToken = default)
    {
        NetworkStream? stream;
        lock (_sync)
        {
            stream = _stream;
        }

        if (stream is null)
        {
            return Result<byte[]>.Fail("TCP 通道尚未打开", "NotOpen");
        }

        if (count <= 0)
        {
            return Result<byte[]>.Ok(Array.Empty<byte>());
        }

        try
        {
            var buffer = new byte[count];
            int total = 0;
            while (total < count)
            {
                int read = await stream.ReadAsync(buffer.AsMemory(total, count - total), cancellationToken)
                    .AsTask().WaitAsync(Configuration.Timeout, cancellationToken).ConfigureAwait(false);
                if (read <= 0)
                {
                    break;
                }

                total += read;
            }

            return total > 0
                ? Result<byte[]>.Ok(buffer.AsSpan(0, total).ToArray())
                : Result<byte[]>.Fail("TCP 读取超时或连接已关闭", "ReadTimeout");
        }
        catch (Exception ex)
        {
            return Result<byte[]>.Fail($"TCP 读取失败：{ex.Message}", ex.GetType().Name);
        }
    }

    /// <inheritdoc/>
    public async Task<Result<byte[]>> QueryAsync(
        ReadOnlyMemory<byte> request, int expectedCount, CancellationToken cancellationToken = default)
    {
        Result<int> writeResult = await WriteAsync(request, cancellationToken).ConfigureAwait(false);
        return writeResult.IsSuccess
            ? await ReadAsync(expectedCount, cancellationToken).ConfigureAwait(false)
            : Result<byte[]>.Fail(writeResult.Message, writeResult.ErrorCode);
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync() => await CloseAsync().ConfigureAwait(false);
}
