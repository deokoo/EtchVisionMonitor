using System.Globalization;
using System.Text;
using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Results;

namespace AutomationFramework.Infrastructure.Communication;

/// <summary>
/// 内存模拟通道：不占用真实端口，写入后生成可预测的响应。
/// Options 可设置 SimulatedResponse（十六进制字符串，支持空格/短横线分隔），未设置时回显请求数据。
/// </summary>
public sealed class SimulatedChannel : IDeviceChannel
{
    private readonly object _sync = new();
    private readonly Queue<byte> _responseBytes = new();
    private byte[] _lastRequest = Array.Empty<byte>();

    /// <summary>创建模拟通道。</summary>
    public SimulatedChannel(ChannelConfiguration configuration)
    {
        Configuration = configuration ?? new ChannelConfiguration();
        Id = string.IsNullOrWhiteSpace(Configuration.PortName)
            ? $"simulated-{Guid.NewGuid():N}"
            : Configuration.PortName;
    }

    /// <inheritdoc/>
    public string Id { get; }

    /// <inheritdoc/>
    public CommunicationProtocol Protocol => Configuration.Protocol;

    /// <inheritdoc/>
    public ChannelConfiguration Configuration { get; }

    /// <inheritdoc/>
    public bool IsOpen { get; private set; }

    /// <inheritdoc/>
    public Task<Result> OpenAsync(CancellationToken cancellationToken = default)
    {
        lock (_sync)
        {
            IsOpen = true;
            _responseBytes.Clear();
            _lastRequest = Array.Empty<byte>();
        }

        return Task.FromResult(Result.Ok());
    }

    /// <inheritdoc/>
    public Task<Result> CloseAsync(CancellationToken cancellationToken = default)
    {
        lock (_sync)
        {
            IsOpen = false;
            _responseBytes.Clear();
        }

        return Task.FromResult(Result.Ok());
    }

    /// <inheritdoc/>
    public Task<Result<int>> WriteAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default)
    {
        if (!IsOpen)
        {
            return Task.FromResult(Result<int>.Fail("模拟通道尚未打开", "NotOpen"));
        }

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            byte[] request = data.ToArray();
            lock (_sync)
            {
                _lastRequest = request;
                byte[] response = BuildResponse(request);
                foreach (byte value in response)
                {
                    _responseBytes.Enqueue(value);
                }
            }

            return Task.FromResult(Result<int>.Ok(request.Length));
        }
        catch (Exception ex)
        {
            return Task.FromResult(Result<int>.Fail($"模拟通道写入失败：{ex.Message}", ex.GetType().Name));
        }
    }

    /// <inheritdoc/>
    public Task<Result<byte[]>> ReadAsync(int count, CancellationToken cancellationToken = default)
    {
        if (!IsOpen)
        {
            return Task.FromResult(Result<byte[]>.Fail("模拟通道尚未打开", "NotOpen"));
        }

        if (count <= 0)
        {
            return Task.FromResult(Result<byte[]>.Ok(Array.Empty<byte>()));
        }

        lock (_sync)
        {
            var buffer = new byte[count];
            for (int i = 0; i < count; i++)
            {
                buffer[i] = _responseBytes.Count > 0
                    ? _responseBytes.Dequeue()
                    : _lastRequest.Length > 0
                        ? _lastRequest[i % _lastRequest.Length]
                        : (byte)0;
            }

            return Task.FromResult(Result<byte[]>.Ok(buffer));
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
    public ValueTask DisposeAsync()
    {
        IsOpen = false;
        _responseBytes.Clear();
        return ValueTask.CompletedTask;
    }

    private byte[] BuildResponse(byte[] request)
    {
        if (Configuration.Options.TryGetValue("SimulatedResponse", out string? hex) &&
            !string.IsNullOrWhiteSpace(hex))
        {
            try
            {
                string normalized = hex.Replace(" ", string.Empty, StringComparison.Ordinal)
                    .Replace("-", string.Empty, StringComparison.Ordinal);
                var bytes = new byte[normalized.Length / 2];
                for (int i = 0; i < bytes.Length; i++)
                {
                    bytes[i] = byte.Parse(
                        normalized.Substring(i * 2, 2),
                        NumberStyles.HexNumber,
                        CultureInfo.InvariantCulture);
                }

                return bytes;
            }
            catch (FormatException)
            {
                // 非法十六进制配置时退化为回显，保证模拟通道始终可用。
            }
        }

        return request.ToArray();
    }
}
