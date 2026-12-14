using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;
using AutomationFramework.Core.Results;

namespace AutomationFramework.Core.Abstractions;

/// <summary>数字量与模拟量 IO 模块契约</summary>
public interface IIoModule : IDevice
{
    IReadOnlyCollection<IoPoint> Points { get; }

    Task<Result<IReadOnlyList<IoValue>>> ReadAllAsync(CancellationToken cancellationToken = default);
    Task<Result<bool>> ReadDigitalAsync(string address, CancellationToken cancellationToken = default);
    Task<Result> WriteDigitalAsync(string address, bool value, CancellationToken cancellationToken = default);
    Task<Result<double>> ReadAnalogAsync(string address, CancellationToken cancellationToken = default);
    Task<Result> WriteAnalogAsync(string address, double value, CancellationToken cancellationToken = default);

    event EventHandler<IoChangedEventArgs>? ValueChanged;
}
