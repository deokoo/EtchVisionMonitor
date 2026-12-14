using AutomationFramework.Core.Enums;

namespace AutomationFramework.Application.Services;

/// <summary>设备状态机，约束合法状态迁移</summary>
public sealed class EquipmentStateMachine
{
    private static readonly IReadOnlyDictionary<DeviceState, DeviceState[]> AllowedTransitions =
        new Dictionary<DeviceState, DeviceState[]>
        {
            [DeviceState.Unknown] = new[] { DeviceState.Idle, DeviceState.Maintenance, DeviceState.Error },
            [DeviceState.Idle] = new[] { DeviceState.Preparing, DeviceState.Running, DeviceState.Maintenance, DeviceState.Alarm, DeviceState.Error, DeviceState.EmergencyStop },
            [DeviceState.Preparing] = new[] { DeviceState.Running, DeviceState.Idle, DeviceState.Error, DeviceState.EmergencyStop },
            [DeviceState.Running] = new[] { DeviceState.Paused, DeviceState.Completed, DeviceState.Idle, DeviceState.Alarm, DeviceState.Error, DeviceState.EmergencyStop },
            [DeviceState.Paused] = new[] { DeviceState.Running, DeviceState.Idle, DeviceState.Error, DeviceState.EmergencyStop },
            [DeviceState.Completed] = new[] { DeviceState.Idle, DeviceState.Preparing, DeviceState.Maintenance, DeviceState.Error },
            [DeviceState.Alarm] = new[] { DeviceState.Idle, DeviceState.Maintenance, DeviceState.Error, DeviceState.EmergencyStop },
            [DeviceState.Maintenance] = new[] { DeviceState.Idle, DeviceState.Error },
            [DeviceState.EmergencyStop] = new[] { DeviceState.Idle, DeviceState.Maintenance },
            [DeviceState.Error] = new[] { DeviceState.Idle, DeviceState.Maintenance }
        };

    public EquipmentStateMachine(DeviceState initialState = DeviceState.Unknown)
    {
        Current = initialState;
    }

    public DeviceState Current { get; private set; }

    public IReadOnlyList<DeviceState> AllowedTargets =>
        AllowedTransitions.TryGetValue(Current, out var targets) ? targets : Array.Empty<DeviceState>();

    public event EventHandler<DeviceState>? StateChanged;

    public bool CanTransition(DeviceState target) => AllowedTargets.Contains(target);

    public bool TryTransition(DeviceState target, out string error)
    {
        if (!CanTransition(target))
        {
            error = $"不允许从 {Current} 切换到 {target}";
            return false;
        }

        Current = target;
        error = string.Empty;
        StateChanged?.Invoke(this, target);
        return true;
    }
}
