using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;
using AutomationFramework.Core.Results;
using AutomationFramework.Core.Services;

namespace AutomationFramework.Infrastructure.Devices;

/// <summary>
/// 模拟相机：生成确定性测试图像，无需任何硬件即可完成采集、触发和实时流演示。
/// </summary>
public sealed class SimulatedCamera : CameraBase
{
    private int _frameId;

    /// <summary>累计采集帧数。</summary>
    private int FrameCount => Volatile.Read(ref _frameId);

    /// <inheritdoc />
    protected override IReadOnlyDictionary<string, string?> BuildStatusDetails() =>
        new Dictionary<string, string?>(base.BuildStatusDetails())
        {
            ["FrameCount"] = FrameCount.ToString(System.Globalization.CultureInfo.InvariantCulture)
        };

    /// <summary>
    /// 构造模拟相机。
    /// </summary>
    /// <param name="configuration">设备配置。</param>
    /// <param name="logger">可选框架日志器。</param>
    public SimulatedCamera(DeviceConfiguration configuration, IFrameworkLogger? logger = null)
        : base(configuration, logger, CameraBackend.Simulated)
    {
    }

    /// <inheritdoc />
    public override async Task<Result<CameraFrame>> CaptureAsync(CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return Result<CameraFrame>.Fail("采集已取消", "CANCELLED");
        }

        var connected = await EnsureConnectedAsync(cancellationToken).ConfigureAwait(false);
        if (!connected.IsSuccess)
        {
            return Result<CameraFrame>.Fail(connected.Message, connected.ErrorCode);
        }

        var settings = Settings;
        var bytesPerPixel = GetBytesPerPixel(settings.PixelFormat);
        var data = new byte[settings.Width * settings.Height * bytesPerPixel];
        var frameId = Interlocked.Increment(ref _frameId);
        GeneratePattern(data, settings.Width, settings.Height, bytesPerPixel, frameId);

        var frame = new CameraFrame
        {
            CameraId = Id,
            Width = settings.Width,
            Height = settings.Height,
            BytesPerPixel = bytesPerPixel,
            PixelFormat = settings.PixelFormat,
            Data = data,
            FrameId = frameId,
            Timestamp = DateTimeOffset.Now
        };
        RaiseFrameCaptured(frame);
        return Result<CameraFrame>.Ok(frame, $"模拟帧 {frameId} 采集成功");
    }

    /// <inheritdoc />
    public override async Task<Result> StartLiveAsync(CancellationToken cancellationToken = default)
    {
        if (IsLive)
        {
            return Result.Ok("实时采集已开启");
        }

        var connected = await EnsureConnectedAsync(cancellationToken).ConfigureAwait(false);
        if (!connected.IsSuccess)
        {
            return connected;
        }

        var frameRate = Settings.FrameRate;
        IsLive = true;
        UpdateStatus(DeviceState.Running, message: $"实时采集已开启（{frameRate:F1} fps）");
        StartLiveLoop(async token => await CaptureAsync(token).ConfigureAwait(false), frameRate);
        return Result.Ok("实时采集已开启");
    }

    /// <inheritdoc />
    public override async Task<Result> TriggerAsync(CancellationToken cancellationToken = default)
    {
        var frame = await CaptureAsync(cancellationToken).ConfigureAwait(false);
        return frame.IsSuccess
            ? Result.Ok($"模拟触发完成，帧号 {frame.Value!.FrameId}")
            : Result.Fail(frame.Message, frame.ErrorCode);
    }

    /// <summary>生成确定性的灰度条纹、网格和移动亮带测试图。</summary>
    private static void GeneratePattern(
        byte[] data,
        int width,
        int height,
        int bytesPerPixel,
        int frameId)
    {
        var barWidth = Math.Max(1, width / 20);
        var barLeft = Math.Abs(frameId * 13) % width;
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var value = (byte)(((x / 8 + y / 8 + frameId) % 32) * 8);
                if ((x + y) % 128 < 4)
                {
                    value = 255;
                }

                if (x >= barLeft && x < barLeft + barWidth)
                {
                    value = (byte)(255 - value);
                }

                var offset = (y * width + x) * bytesPerPixel;
                switch (bytesPerPixel)
                {
                    case 1:
                        data[offset] = value;
                        break;
                    case 2:
                        data[offset] = value;
                        data[offset + 1] = value;
                        break;
                    default:
                        data[offset] = value;
                        data[offset + 1] = (byte)((x * 255) / Math.Max(1, width - 1));
                        data[offset + 2] = (byte)((y * 255) / Math.Max(1, height - 1));
                        break;
                }
            }
        }
    }

    /// <summary>确保模拟相机已连接，便于无硬件场景直接采集。</summary>
    private async Task<Result> EnsureConnectedAsync(CancellationToken cancellationToken)
    {
        if (ConnectionState == DeviceConnectionState.Connected)
        {
            return Result.Ok();
        }

        if (ConnectionState == DeviceConnectionState.Fault)
        {
            return Result.Fail("模拟相机处于故障状态", "DEVICE_FAULT");
        }

        return await ConnectAsync(cancellationToken).ConfigureAwait(false);
    }
}
