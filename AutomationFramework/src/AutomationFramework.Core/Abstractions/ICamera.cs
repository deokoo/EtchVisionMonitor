using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;
using AutomationFramework.Core.Results;

namespace AutomationFramework.Core.Abstractions;

/// <summary>相机统一契约，支持海康/ Basler/大恒/模拟源</summary>
public interface ICamera : IDevice
{
    CameraBackend Backend { get; }
    CameraSettings Settings { get; }
    CameraCapabilities Capabilities { get; }
    bool IsLive { get; }

    Task<Result<CameraFrame>> CaptureAsync(CancellationToken cancellationToken = default);
    Task<Result> StartLiveAsync(CancellationToken cancellationToken = default);
    Task<Result> StopLiveAsync(CancellationToken cancellationToken = default);
    Task<Result> TriggerAsync(CancellationToken cancellationToken = default);
    Task<Result> ApplySettingsAsync(CameraSettings settings, CancellationToken cancellationToken = default);

    event EventHandler<CameraFrame>? FrameCaptured;
}
