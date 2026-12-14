using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Infrastructure.Communication;
using Xunit;

namespace AutomationFramework.Tests.Tests;

public class SimulatedPlcClientTests
{
    [Fact]
    public async Task ReadWriteBit_ShouldRoundTrip()
    {
        var configuration = new DeviceConfiguration
        {
            Id = "plc.test",
            Name = "测试 PLC",
            Category = DeviceCategory.Plc,
            Mode = DeviceMode.Simulation
        };

        var client = new SimulatedPlcClient(configuration);
        await client.InitializeAsync();
        await client.ConnectAsync();

        var write = await client.WriteBitAsync("M0", true);
        var read = await client.ReadBitAsync("M0");

        Assert.True(write.IsSuccess);
        Assert.True(read.IsSuccess);
        Assert.True(read.Value);
    }

    [Fact]
    public async Task Start_ShouldPublishLiveStatusDetails()
    {
        var client = new SimulatedPlcClient(CreateConfiguration());
        await client.InitializeAsync();
        await client.ConnectAsync();

        var idle = (await client.GetStatusAsync()).Value!.Details;
        Assert.Equal("OFF", idle["M0"]);

        await client.StartAsync();
        await Task.Delay(1300);
        var running = (await client.GetStatusAsync()).Value!.Details;
        Assert.Equal("ON", running["M0"]);
        Assert.True(int.Parse(running["D100"]!, System.Globalization.CultureInfo.InvariantCulture) > 0);
        Assert.NotEqual(idle["D101"], running["D101"]);
        Assert.True(running.ContainsKey("Protocol"));

        await client.StopAsync();
        Assert.Equal("OFF", (await client.GetStatusAsync()).Value!.Details["M0"]);
        await client.DisposeAsync();
    }

    [Fact]
    public async Task IoModule_StartShouldPublishLiveStatusDetails()
    {
        var module = new AutomationFramework.Infrastructure.Devices.SimulatedIoModule(new DeviceConfiguration
        {
            Id = "io.test",
            Name = "测试 IO",
            Category = DeviceCategory.Io,
            Mode = DeviceMode.Simulation
        });
        await module.InitializeAsync();
        await module.ConnectAsync();

        var idle = (await module.GetStatusAsync()).Value!.Details;
        Assert.Equal("OFF", idle["DI0"]);
        Assert.StartsWith("0.000 V", idle["AI0"]);

        await module.StartAsync();
        await Task.Delay(1300);
        var running = (await module.GetStatusAsync()).Value!.Details;
        Assert.NotEqual(idle["AI0"], running["AI0"]);
        Assert.Contains(" V", running["AI0"]);
        var digital = await module.ReadDigitalAsync("DI0");
        Assert.True(digital.IsSuccess);

        await module.DisconnectAsync();
        await module.DisposeAsync();
    }

    private static DeviceConfiguration CreateConfiguration() => new()
    {
        Id = "plc.test",
        Name = "测试 PLC",
        Category = DeviceCategory.Plc,
        Mode = DeviceMode.Simulation
    };
}
