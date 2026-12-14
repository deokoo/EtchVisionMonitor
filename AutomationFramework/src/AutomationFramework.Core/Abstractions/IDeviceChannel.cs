using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Results;

namespace AutomationFramework.Core.Abstractions;

/// <summary>底层字节通道，Serial/TCP/UDP 及各工业协议适配器均可实现</summary>
public interface IDeviceChannel : IAsyncDisposable
{
    string Id { get; }
    CommunicationProtocol Protocol { get; }
    ChannelConfiguration Configuration { get; }
    bool IsOpen { get; }

    Task<Result> OpenAsync(CancellationToken cancellationToken = default);
    Task<Result> CloseAsync(CancellationToken cancellationToken = default);
    Task<Result<int>> WriteAsync(ReadOnlyMemory<byte> data, CancellationToken cancellationToken = default);
    Task<Result<byte[]>> ReadAsync(int count, CancellationToken cancellationToken = default);
    Task<Result<byte[]>> QueryAsync(ReadOnlyMemory<byte> request, int expectedCount, CancellationToken cancellationToken = default);
}
