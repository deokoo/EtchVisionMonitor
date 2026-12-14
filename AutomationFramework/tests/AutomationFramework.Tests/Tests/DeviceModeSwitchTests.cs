using AutomationFramework.Application.Services;
using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Services;
using AutomationFramework.Infrastructure.Devices;
using Xunit;

namespace AutomationFramework.Tests.Tests;

/// <summary>全局模式切换：真实后端缺失时逐台回退，设备上报的模式必须与创建出的实现一致。</summary>
public sealed class DeviceModeSwitchTests
{
    [Fact]
    public async Task SwitchGlobalMode_ShouldReportActualModeAndExplainFallback()
    {
        var configuration = CreateConfiguration();
        var logger = new NoopLogger();
        var policy = new DeviceModePolicy(configuration, logger);
        var registry = new DeviceRegistry(logger);
        var manager = new DeviceManager(registry, new DeviceFactory(policy, logger), policy, configuration, logger);
        string? completedMessage = null;
        manager.ModeSwitchCompleted += (_, args) => completedMessage = args.Message;

        await manager.InitializeAsync();
        Assert.All(registry.Devices, device => Assert.Equal(DeviceMode.Simulation, device.Mode));

        var result = await manager.SwitchGlobalModeAsync(DeviceMode.Real);
        Assert.False(result.IsSuccess);
        Assert.Contains("未配置真实后端", result.Message);
        Assert.Contains("未配置真实实现", result.Message);

        // 真实 PLC 驱动虽然离线，但上报的应是目标模式（而不是配置中的 Simulation）。
        Assert.Equal(DeviceMode.Real, registry.Devices.Single(device => device.Id == "plc.sim").Mode);
        // 缺少真实实现的设备保持模拟，不能伪装成 Real。
        foreach (var id in new[] { "io.sim", "camera.sim", "process.sim" })
        {
            Assert.Equal(DeviceMode.Simulation, registry.Devices.Single(device => device.Id == id).Mode);
        }

        Assert.NotNull(completedMessage);
        Assert.Contains("已保持 Simulation", completedMessage);

        await manager.SwitchGlobalModeAsync(DeviceMode.Simulation);
        Assert.All(registry.Devices, device => Assert.Equal(DeviceMode.Simulation, device.Mode));
        await manager.DisposeAsync();
    }

    private static AppConfiguration CreateConfiguration() => new()
    {
        Simulation = new SimulationConfiguration { DefaultMode = DeviceMode.Simulation },
        Devices =
        [
            new DeviceConfiguration
            {
                Id = "plc.sim", Category = DeviceCategory.Plc, Mode = DeviceMode.Simulation, Enabled = true,
                Channel = new ChannelConfiguration
                {
                    Protocol = CommunicationProtocol.ModbusTcp, Host = "127.0.0.1", Port = 502,
                    Timeout = TimeSpan.FromMilliseconds(200)
                }
            },
            new DeviceConfiguration { Id = "io.sim", Category = DeviceCategory.Io, Mode = DeviceMode.Simulation, Enabled = true },
            new DeviceConfiguration
            {
                Id = "camera.sim", Category = DeviceCategory.Camera, Mode = DeviceMode.Simulation, Enabled = true,
                Camera = new CameraConfiguration { Backend = CameraBackend.Simulated }
            },
            new DeviceConfiguration { Id = "process.sim", Category = DeviceCategory.Process, Mode = DeviceMode.Simulation, Enabled = true }
        ]
    };

    private sealed class NoopLogger : IFrameworkLogger
    {
        public void Log(LogLevel level, string message, Exception? exception = null,
            IReadOnlyDictionary<string, object?>? properties = null, string? source = null)
        {
        }
    }
}
