using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;
using AutomationFramework.Core.Results;
using AutomationFramework.Core.Services;

namespace AutomationFramework.Infrastructure.Devices;

/// <summary>
/// 厂商相机协议骨架：未部署厂商 SDK 时以明确结果失败，不引入任何不存在的 NuGet 包。
/// </summary>
public abstract class VendorCameraBase : CameraBase
{
    /// <summary>
    /// 构造厂商相机基类实例。
    /// </summary>
    protected VendorCameraBase(
        DeviceConfiguration configuration,
        IFrameworkLogger? logger,
        CameraBackend backend)
        : base(configuration, logger, backend)
    {
    }

    /// <summary>获取厂商 SDK 显示名称。</summary>
    protected abstract string SdkName { get; }

    /// <inheritdoc />
    public override Task<Result> ConnectAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(SdkFailure("连接"));

    /// <inheritdoc />
    public override Task<Result<CameraFrame>> CaptureAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(Result<CameraFrame>.Fail(SdkFailure("采集").Message, "SDK_NOT_AVAILABLE"));

    /// <inheritdoc />
    public override Task<Result> StartLiveAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(SdkFailure("开启实时流"));

    /// <inheritdoc />
    public override Task<Result> TriggerAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(SdkFailure("硬件触发"));

    /// <inheritdoc />
    public override Task<Result> ApplySettingsAsync(
        CameraSettings settings,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(SdkFailure("应用参数"));

    /// <summary>构造缺少 SDK 的失败结果。</summary>
    protected Result SdkFailure(string operation)
    {
        var message = $"{SdkName} 未在运行时部署，无法{operation}；请使用模拟相机或安装对应 SDK 后重新编译适配器";
        Log(LogLevel.Warning, message);
        return Result.Fail(message, "SDK_NOT_AVAILABLE");
    }
}
