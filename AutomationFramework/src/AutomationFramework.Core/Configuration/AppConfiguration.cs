using AutomationFramework.Core.Enums;

namespace AutomationFramework.Core.Configuration;

/// <summary>应用配置根对象</summary>
public sealed class AppConfiguration
{
    public AppTheme Theme { get; init; } = AppTheme.IndustrialBlue;
    public AppLanguage Language { get; init; } = AppLanguage.Chinese;
    public string ApplicationName { get; init; } = "通用自动化设备上位机框架";
    public SimulationConfiguration Simulation { get; init; } = new();
    public DatabaseConfiguration Database { get; init; } = new();
    public SecsGemConfiguration SecsGem { get; init; } = new();
    public E84Configuration E84 { get; init; } = new();
    public List<DeviceConfiguration> Devices { get; init; } = new();
    public List<PluginConfiguration> Plugins { get; init; } = new();
}

/// <summary>全局模拟与单设备覆盖配置</summary>
public sealed class SimulationConfiguration
{
    public DeviceMode DefaultMode { get; init; } = DeviceMode.Simulation;
    public Dictionary<string, DeviceMode> DeviceOverrides { get; init; } = new();
}

/// <summary>SQLite 数据库配置</summary>
public sealed class DatabaseConfiguration
{
    public string ConnectionString { get; init; } = "Data Source=automation.db";
    public bool InitializeSchema { get; init; } = true;
}

/// <summary>SECS/GEM 配置</summary>
public sealed class SecsGemConfiguration
{
    public bool Enabled { get; init; }
    public string Host { get; init; } = "127.0.0.1";
    public int Port { get; init; } = 5000;
    public ushort DeviceId { get; init; } = 1;
    public string ModelName { get; init; } = "AUTO-FRAMEWORK";
    public string SoftwareRevision { get; init; } = "1.0.0";
}

/// <summary>E84 配置</summary>
public sealed class E84Configuration
{
    public bool Enabled { get; init; }
    public string? PortName { get; init; }
    public int PortId { get; init; } = 1;
    public Dictionary<string, string> SignalMappings { get; init; } = new();
}
