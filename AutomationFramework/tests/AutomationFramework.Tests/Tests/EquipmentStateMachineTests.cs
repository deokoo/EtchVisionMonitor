using AutomationFramework.Application.Services;
using AutomationFramework.Core.Enums;
using Xunit;

namespace AutomationFramework.Tests.Tests;

public class EquipmentStateMachineTests
{
    [Fact]
    public void TryTransition_ShouldRejectInvalidTransition()
    {
        var machine = new EquipmentStateMachine(DeviceState.Unknown);

        Assert.True(machine.TryTransition(DeviceState.Idle, out _));
        Assert.False(machine.TryTransition(DeviceState.Completed, out var error));
        Assert.Contains("不允许", error);
    }

    [Fact]
    public void TryTransition_ShouldRaiseStateChanged()
    {
        var machine = new EquipmentStateMachine(DeviceState.Unknown);
        DeviceState? raised = null;
        machine.StateChanged += (_, state) => raised = state;

        Assert.True(machine.TryTransition(DeviceState.Idle, out _));
        Assert.Equal(DeviceState.Idle, raised);
        Assert.Equal(DeviceState.Idle, machine.Current);
    }
}
