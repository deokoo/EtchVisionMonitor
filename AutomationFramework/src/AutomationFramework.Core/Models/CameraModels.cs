using AutomationFramework.Core.Enums;

namespace AutomationFramework.Core.Models;

/// <summary>相机采集帧，不依赖任何 UI 图像类型</summary>
public sealed class CameraFrame
{
    public string CameraId { get; init; } = string.Empty;
    public int Width { get; init; }
    public int Height { get; init; }
    public int BytesPerPixel { get; init; } = 1;
    public string PixelFormat { get; init; } = "Mono8";
    public required byte[] Data { get; init; }
    public int FrameId { get; init; }
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.Now;
}

/// <summary>相机参数</summary>
public sealed class CameraSettings
{
    public int Width { get; init; } = 1920;
    public int Height { get; init; } = 1080;
    public string PixelFormat { get; init; } = "Mono8";
    public int ExposureUs { get; init; } = 1000;
    public double Gain { get; init; }
    public double FrameRate { get; init; } = 30;
    public bool AutoExposure { get; init; } = true;
    public IReadOnlyDictionary<string, string> VendorSettings { get; init; } = new Dictionary<string, string>();
}

/// <summary>相机能力描述</summary>
public sealed class CameraCapabilities
{
    public CameraBackend Backend { get; init; } = CameraBackend.Simulated;
    public IReadOnlyList<string> PixelFormats { get; init; } = Array.Empty<string>();
    public int MaxWidth { get; init; }
    public int MaxHeight { get; init; }
    public bool SupportsHardwareTrigger { get; init; }
    public bool SupportsLiveStream { get; init; } = true;
}
