using System.Net.Sockets;
using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Results;

namespace AutomationFramework.Infrastructure.Communication;

/// <summary>基于 UdpClient 的 UDP 通道。</summary>
public sealed class UdpChannel : IDeviceChannel
{
    private readonly object _sync = new();
    private UdpClient? _client;

    /// <summary>创建 UDP 通道。</summary>
    public UdpChannel(ChannelConfiguration configuration)
    {
        Configuration = configuration ?? new ChannelConfiguration();
        Id = string.IsNullOrWhiteSpace(Configuration.Host)
            ? $"udp-{Guid.NewGuid():N}"
            : $"{Configuration.Host}:{Configuration.Port}";
    }

    /// <inheritdoc/>
    public string Id { get; }

    /// <inheritdoc/>
    public CommunicationProtocol Protocol => Configuration.Protocol;

    /// <inheritdoc/>
    public ChannelConfiguration Configuration { get; }

    /// <inheritdoc/>
    public bool IsOpen => _client is not null;

    /// <inheritdoc/>
    public Task<Result> OpenAsync(CancellationToken cancellationToken = default)
    {
        lock (_sync)
        {
            if (IsOpen)
            {
                return Task.FromResult(Result.Ok());
            }

            if (string.IsNullOrWhiteSpace(Configuration.Host) || Configuration.Port <= 0)
            {
                return Task.FromResult(Result.Fail("UDP 配置缺少有效的 Host/Port", "MissingEndpoint"));
            }

            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                var client = new UdpClient();
                client.Client.ReceiveTimeout = (int)Configuration.Timeout.TotalMilliseconds;
                client.Client.SendTimeout = (int)Configuration.Timeout.TotalMilliseconds;
                client.Connect(Configuration.Host!, Configuration.Port);
                _client = client;
                return Task.FromResult(Result.Ok());
            }
            catch (Exception ex)
            {
                return Task.FromResult(Result.Fail($"连接 UDP {Id} 失败：{ex.Message}", ex.GetType().Name));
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
                _client?.Dispose();
                _client = null;
                return Task.FromResult(Result.Ok());
            }
            catch (Exception ex)
            {
                return Task.FromResult(Result.Fail($"关闭 UDP 通道失败：{ex.Message}", ex.GetType().Name));
            }
        }
    }

    /// <inheritdoc/>
    public async Task<Result<int>> WriteAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
    {
        UdpClient? client;
        lock (_sync)
        {
            client = _client;
        }

        if (client is null)
        {
            return Result<int>.Fail("UDP 通道尚未打开", "NotOpen");
        }

        try
        {
            int written = await client.SendAsync(data, cancellationToken).AsTask()
                .WaitAsync(Configuration.Timeout, cancellationToken).ConfigureAwait(false);
            return Result<int>.Ok(written);
        }
        catch (Exception ex)
        {
            return Result<int>.Fail($"UDP 写入失败：{ex.Message}", ex.GetType().Name);
        }
    }

    /// <inheritdoc/>
    public async Task<Result<byte[]>> ReadAsync(int count, CancellationToken cancellationToken = default)
    {
        UdpClient? client;
        lock (_sync)
        {
            client = _client;
        }

        if (client is null)
        {
            return Result<byte[]>.Fail("UDP 通道尚未打开", "NotOpen");
        }

        try
        {
            UdpReceiveResult received = await client.ReceiveAsync(cancellationToken).AsTask()
                .WaitAsync(Configuration.Timeout, cancellationToken).ConfigureAwait(false);
            byte[] buffer = received.Buffer;
            int length = count > 0 ? Math.Min(count, buffer.Length) : buffer.Length;
            return Result<byte[]>.Ok(buffer.AsSpan(0, length).ToArray());
        }
        catch (Exception ex)
        {
            return Result<byte[]>.Fail($"UDP 读取失败：{ex.Message}", ex.GetType().Name);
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
