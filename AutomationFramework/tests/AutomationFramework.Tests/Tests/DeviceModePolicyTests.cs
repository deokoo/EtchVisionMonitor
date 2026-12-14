using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Infrastructure.Devices;
using AutomationFramework.Infrastructure.Services;
using Xunit;

namespace AutomationFramework.Tests.Tests;

public class DeviceModePolicyTests
{
    [Fact]
    public void ResolveMode_ShouldUseOverrideThenGlobal()
    {
        var configuration = new AppConfiguration
        {
            Simulation = new SimulationConfiguration
            {
                DefaultMode = DeviceMode.Simulation,
                DeviceOverrides = new Dictionary<string, DeviceMode>
                {
                    ["device-a"] = DeviceMode.Real
                }
            }
        };

        var policy = new DeviceModePolicy(configuration, new NullFrameworkLogger());

        Assert.Equal(DeviceMode.Simulation, policy.GlobalMode);
        Assert.Equal(DeviceMode.Real, policy.ResolveMode("device-a"));
        Assert.Equal(DeviceMode.Simulation, policy.ResolveMode("device-b"));

        policy.SetGlobalMode(DeviceMode.Real);
        Assert.Equal(DeviceMode.Real, policy.ResolveMode("device-b"));

        policy.SetDeviceMode("device-b", DeviceMode.Simulation);
        Assert.Equal(DeviceMode.Simulation, policy.ResolveMode("device-b"));
    }
}
