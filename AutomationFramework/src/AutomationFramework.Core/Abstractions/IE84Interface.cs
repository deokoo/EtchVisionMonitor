using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;
using AutomationFramework.Core.Results;

namespace AutomationFramework.Core.Abstractions;

/// <summary>E84 端口搬运接口契约</summary>
public interface IE84Interface : IDevice
{
    E84PortState PortState { get; }

    Task<Result<E84SignalSet>> ReadSignalsAsync(CancellationToken cancellationToken = default);
    Task<Result> WriteSignalsAsync(E84SignalSet signals, CancellationToken cancellationToken = default);
    Task<Result> SetSignalAsync(string signalName, bool value, CancellationToken cancellationToken = default);
    Task<Result> RequestTransferAsync(E84TransferInfo transfer, CancellationToken cancellationToken = default);
    Task<Result> AbortTransferAsync(int portId, CancellationToken cancellationToken = default);

    event EventHandler<E84SignalChangedEventArgs>? SignalChanged;
    event EventHandler<E84TransferStateChangedEventArgs>? TransferStateChanged;
}
