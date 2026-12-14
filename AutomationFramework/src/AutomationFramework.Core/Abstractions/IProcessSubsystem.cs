using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;
using AutomationFramework.Core.Results;

namespace AutomationFramework.Core.Abstractions;

/// <summary>射频电源、质量流量、真空泵、压力计、温控器等工艺子系统契约</summary>
public interface IProcessSubsystem : IDevice
{
    ProcessSubsystemType Type { get; }

    Task<Result> EnableAsync(CancellationToken cancellationToken = default);
    Task<Result> DisableAsync(CancellationToken cancellationToken = default);
    Task<Result> SetParameterAsync(string name, double value, CancellationToken cancellationToken = default);
    Task<Result<double>> ReadParameterAsync(string name, CancellationToken cancellationToken = default);
    Task<Result<ProcessTelemetry>> ReadTelemetryAsync(CancellationToken cancellationToken = default);
}
