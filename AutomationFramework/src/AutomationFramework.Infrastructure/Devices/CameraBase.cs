using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;
using AutomationFramework.Core.Results;
using AutomationFramework.Core.Services;

namespace AutomationFramework.Infrastructure.Devices;

/// <summary>
/// 相机实现公共基类，负责相机参数、能力描述、实时采集循环与帧事件。
/// </summary>
public abstract class CameraBase : DeviceBase, ICamera
{
    private readonly object _settingsLock = new();
    private CancellationTokenSource? _liveCts;
    private Task? _liveTask;

    /// <summary>
    /// 使用相机配置构造基类实例。
    /// </summary>
    protected CameraBase(
        DeviceConfiguration configuration,
        IFrameworkLogger? logger,
        CameraBackend backend)
        : base(configuration, logger)
    {
        Backend = backend;
        var camera = configuration.Camera ?? new CameraConfiguration();
        _settings = new CameraSettings
        {
            Width = Math.Max(1, camera.Width),
            Height = Math.Max(1, camera.Height),
            PixelFormat = string.IsNullOrWhiteSpace(camera.PixelFormat) ? "Mono8" : camera.PixelFormat,
            ExposureUs = Math.Max(0, camera.ExposureUs),
            Gain = camera.Gain,
            FrameRate = camera.FrameRate > 0 ? camera.FrameRate : 30,
            AutoExposure = camera.AutoExposure,
            VendorSettings = new Dictionary<string, string>(camera.VendorSettings)
        };
        Capabilities = new CameraCapabilities
        {
            Backend = backend,
            PixelFormats = new[] { "Mono8", "RGB24", "BGR24" },
            MaxWidth = 4096,
            MaxHeight = 4096,
            SupportsHardwareTrigger = true,
            SupportsLiveStream = true
        };
    }

    private CameraSettings _settings;

    /// <inheritdoc />
    public CameraBackend Backend { get; }

    /// <inheritdoc />
    public CameraSettings Settings
    {
        get
        {
            lock (_settingsLock)
            {
                return _settings;
            }
        }
    }

    /// <inheritdoc />
    public CameraCapabilities Capabilities { get; }

    /// <inheritdoc />
    public bool IsLive { get; protected set; }

    /// <inheritdoc />
    public event EventHandler<CameraFrame>? FrameCaptured;

    /// <inheritdoc />
    public abstract Task<Result<CameraFrame>> CaptureAsync(CancellationToken cancellationToken = default);

    /// <inheritdoc />
    public abstract Task<Result> StartLiveAsync(CancellationToken cancellationToken = default);

    /// <inheritdoc />
    public virtual async Task<Result> StopLiveAsync(CancellationToken cancellationToken = default)
    {
        await StopLiveLoopAsync().ConfigureAwait(false);
        if (!IsLive)
        {
            return Result.Ok("相机未处于实时采集状态");
        }

        IsLive = false;
        UpdateStatus(message: "实时采集已停止");
        return Result.Ok("实时采集已停止");
    }

    /// <inheritdoc />
    public abstract Task<Result> TriggerAsync(CancellationToken cancellationToken = default);

    /// <inheritdoc />
    public virtual Task<Result> ApplySettingsAsync(
        CameraSettings settings,
        CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromResult(Result.Fail("应用相机参数已取消", "CANCELLED"));
        }

        if (settings is null)
        {
            return Task.FromResult(Result.Fail("相机参数不能为空", "ARGUMENT_NULL"));
        }

        if (settings.Width <= 0 || settings.Width > Capabilities.MaxWidth ||
            settings.Height <= 0 || settings.Height > Capabilities.MaxHeight)
        {
            return Task.FromResult(Result.Fail(
                $"分辨率超出范围：{settings.Width}x{settings.Height}",
                "INVALID_RESOLUTION"));
        }

        if (!Capabilities.PixelFormats.Contains(settings.PixelFormat))
        {
            return Task.FromResult(Result.Fail($"不支持的像素格式：{settings.PixelFormat}", "INVALID_PIXEL_FORMAT"));
        }

        if (settings.FrameRate <= 0 || settings.FrameRate > 1000)
        {
            return Task.FromResult(Result.Fail($"帧率超出范围：{settings.FrameRate}", "INVALID_FRAME_RATE"));
        }

        var normalized = new CameraSettings
        {
            Width = settings.Width,
            Height = settings.Height,
            PixelFormat = settings.PixelFormat,
            ExposureUs = Math.Max(0, settings.ExposureUs),
            Gain = settings.Gain,
            FrameRate = settings.FrameRate,
            AutoExposure = settings.AutoExposure,
            VendorSettings = new Dictionary<string, string>(settings.VendorSettings)
        };
        lock (_settingsLock)
        {
            _settings = normalized;
        }

        UpdateStatus(message: "相机参数已应用");
        Log(LogLevel.Information, $"相机 {Id} 参数已更新：{normalized.Width}x{normalized.Height} {normalized.PixelFormat}");
        return Task.FromResult(Result.Ok("相机参数已应用"));
    }

    /// <inheritdoc />
    public override async ValueTask DisposeAsync()
    {
        await StopLiveLoopAsync().ConfigureAwait(false);
        await base.DisposeAsync().ConfigureAwait(false);
    }

    /// <summary>相机状态明细：后端、成像参数与实时采集状态，派生类可追加帧计数等实时数据。</summary>
    protected override IReadOnlyDictionary<string, string?> BuildStatusDetails()
    {
        var settings = Settings;
        var details = new Dictionary<string, string?>(base.BuildStatusDetails())
        {
            ["Backend"] = Backend.ToString(),
            ["Resolution"] = FormattableString.Invariant($"{settings.Width} × {settings.Height}"),
            ["FrameRate"] = FormattableString.Invariant($"{settings.FrameRate:F1} fps"),
            ["Exposure"] = FormattableString.Invariant($"{settings.ExposureUs} µs"),
            ["Gain"] = settings.Gain.ToString("G", System.Globalization.CultureInfo.InvariantCulture),
            ["PixelFormat"] = settings.PixelFormat,
            ["Live"] = IsLive ? "ON" : "OFF"
        };
        return details;
    }

    /// <summary>将参数写入派生类厂商设置字典。</summary>
    protected void SetVendorSettings(CameraSettings settings)
    {
        lock (_settingsLock)
        {
            _settings = settings;
        }
    }

    /// <summary>触发帧到达事件。</summary>
    protected void RaiseFrameCaptured(CameraFrame frame) => FrameCaptured?.Invoke(this, frame);

    /// <summary>获取每像素字节数。</summary>
    protected static int GetBytesPerPixel(string pixelFormat) => pixelFormat switch
    {
        "RGB24" or "BGR24" => 3,
        "Mono16" => 2,
        _ => 1
    };

    /// <summary>启动定时实时采集循环。</summary>
    protected void StartLiveLoop(Func<CancellationToken, Task> onTick, double frameRate)
    {
        if (_liveTask is { IsCompleted: false })
        {
            return;
        }

        _liveCts = new CancellationTokenSource();
        var token = _liveCts.Token;
        var period = TimeSpan.FromMilliseconds(Math.Max(1, 1000.0 / Math.Max(1.0, frameRate)));
        _liveTask = Task.Run(async () =>
        {
            using var timer = new PeriodicTimer(period);
            try
            {
                while (!token.IsCancellationRequested && await timer.WaitForNextTickAsync(token).ConfigureAwait(false))
                {
                    await onTick(token).ConfigureAwait(false);
                }
            }
            catch (OperationCanceledException)
            {
                // 正常停止。
            }
            catch (Exception ex)
            {
                Log(LogLevel.Error, $"相机 {Id} 实时采集循环异常", ex);
                IsLive = false;
                UpdateStatus(DeviceState.Error, isHealthy: false, message: "实时采集循环异常");
            }
        }, token);
    }

    /// <summary>停止定时实时采集循环。</summary>
    protected async Task StopLiveLoopAsync()
    {
        var cts = _liveCts;
        var task = _liveTask;
        _liveCts = null;
        _liveTask = null;
        if (cts is null)
        {
            return;
        }

        try
        {
            cts.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // 已释放，忽略。
        }

        if (task is not null)
        {
            try
            {
                await task.ConfigureAwait(false);
            }
            catch (Exception ex)
            {
                Log(LogLevel.Warning, $"相机 {Id} 停止实时采集时发生异常", ex);
            }
        }

        cts.Dispose();
    }
}
