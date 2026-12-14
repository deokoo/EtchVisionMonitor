using AutomationFramework.Core.Enums;

namespace AutomationFramework.Core.Configuration;

/// <summary>设备配置。厂商差异通过 Parameters 扩展，避免 Core 依赖具体 SDK。</summary>
public sealed class DeviceConfiguration
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public DeviceCategory Category { get; init; } = DeviceCategory.Generic;
    public DeviceMode Mode { get; init; } = DeviceMode.Simulation;
    public bool Enabled { get; init; } = true;
    public string? Description { get; init; }
    public ChannelConfiguration? Channel { get; init; }
    public CameraConfiguration? Camera { get; init; }
    public MotionConfiguration? Motion { get; init; }
    public Dictionary<string, string> Parameters { get; init; } = new();

    public string GetParameter(string key, string defaultValue = "") =>
        Parameters.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value) ? value : defaultValue;

    public int GetInt(string key, int defaultValue = 0) =>
        int.TryParse(GetParameter(key), out var value) ? value : defaultValue;

    public double GetDouble(string key, double defaultValue = 0) =>
        double.TryParse(GetParameter(key), out var value) ? value : defaultValue;

    public bool GetBool(string key, bool defaultValue = false) =>
        bool.TryParse(GetParameter(key), out var value) ? value : defaultValue;
}

/// <summary>通用通信通道配置，覆盖 Serial/TCP/UDP 及各工业协议。</summary>
public sealed class ChannelConfiguration
{
    public CommunicationProtocol Protocol { get; init; } = CommunicationProtocol.Custom;
    public string? PortName { get; init; }
    public int BaudRate { get; init; } = 9600;
    public int DataBits { get; init; } = 8;
    public string Parity { get; init; } = "None";
    public string StopBits { get; init; } = "One";
    public string? Host { get; init; }
    public int Port { get; init; }
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(3);
    public int RetryCount { get; init; } = 2;
    public Dictionary<string, string> Options { get; init; } = new();
}

/// <summary>相机配置</summary>
public sealed class CameraConfiguration
{
    public CameraBackend Backend { get; init; } = CameraBackend.Simulated;
    public int Width { get; init; } = 1920;
    public int Height { get; init; } = 1080;
    public string PixelFormat { get; init; } = "Mono8";
    public int ExposureUs { get; init; } = 1000;
    public double Gain { get; init; }
    public double FrameRate { get; init; } = 30;
    public bool AutoExposure { get; init; } = true;
    public Dictionary<string, string> VendorSettings { get; init; } = new();
}

/// <summary>运动控制器配置</summary>
public sealed class MotionConfiguration
{
    public MotionControllerBackend Backend { get; init; } = MotionControllerBackend.Simulated;
    public int AxisCount { get; init; } = 3;
    public int PollingIntervalMs { get; init; } = 50;
    public Dictionary<string, string> VendorSettings { get; init; } = new();
}

/// <summary>插件配置</summary>
public sealed class PluginConfiguration
{
    public string Id { get; init; } = string.Empty;
    public bool Enabled { get; init; } = true;
    public string? AssemblyPath { get; init; }
    public string? TypeName { get; init; }
    public Dictionary<string, string> Settings { get; init; } = new();
}
