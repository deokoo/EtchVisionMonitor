using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;
using AutomationFramework.Core.Results;
using AutomationFramework.Core.Services;

namespace AutomationFramework.Application.Services;

/// <summary>统一编排所有设备的生命周期</summary>
public sealed class EquipmentController
{
    private readonly IDeviceRegistry _devices;
    private readonly IFrameworkLogger _logger;

    public EquipmentController(IDeviceRegistry devices, IFrameworkLogger logger)
    {
        _devices = devices;
        _logger = logger;
    }

    public DeviceState State { get; private set; } = DeviceState.Unknown;

    public event EventHandler<DeviceState>? StateChanged;

    public async Task<Result> InitializeAllAsync(CancellationToken cancellationToken = default) =>
        await ExecuteAllAsync("初始化", (device, token) => device.InitializeAsync(token), cancellationToken);

    public async Task<Result> ConnectAllAsync(CancellationToken cancellationToken = default)
    {
        var result = await ExecuteAllAsync("连接", (device, token) => device.ConnectAsync(token), cancellationToken);
        if (result.IsSuccess)
        {
            SetState(DeviceState.Idle);
        }

        return result;
    }

    public async Task<Result> StartAllAsync(CancellationToken cancellationToken = default)
    {
        var result = await ExecuteAllAsync("启动", (device, token) => device.StartAsync(token), cancellationToken);
        if (result.IsSuccess)
        {
            SetState(DeviceState.Running);
        }

        return result;
    }

    public async Task<Result> StopAllAsync(CancellationToken cancellationToken = default)
    {
        var result = await ExecuteAllAsync("停止", (device, token) => device.StopAsync(token), cancellationToken);
        SetState(DeviceState.Idle);
        return result;
    }

    public async Task<Result> ShutdownAsync(CancellationToken cancellationToken = default)
    {
        var stopResult = await StopAllAsync(cancellationToken);
        var disconnectResult = await ExecuteAllAsync(
            "断开",
            (device, token) => device.DisconnectAsync(token),
            cancellationToken);

        SetState(DeviceState.Unknown);
        return stopResult.IsSuccess ? disconnectResult : stopResult;
    }

    public Task<Result<IReadOnlyList<DeviceStatus>>> GetStatusesAsync(CancellationToken cancellationToken = default) =>
        _devices.GetAllStatusAsync(cancellationToken);

    private async Task<Result> ExecuteAllAsync(
        string action,
        Func<IDevice, CancellationToken, Task<Result>> operation,
        CancellationToken cancellationToken)
    {
        var failures = new List<string>();

        foreach (var device in _devices.Devices)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var result = await operation(device, cancellationToken);
            if (!result.IsSuccess)
            {
                var message = $"设备 {device.Id} {action}失败：{result.Message}";
                failures.Add(message);
                _logger.Log(LogLevel.Warning, message, source: nameof(EquipmentController));
            }
        }

        return failures.Count == 0
            ? Result.Ok($"全部设备{action}完成")
            : Result.Fail(string.Join("；", failures), "DEVICE_OPERATION_FAILED");
    }

    private void SetState(DeviceState state)
    {
        if (State == state)
        {
            return;
        }

        State = state;
        StateChanged?.Invoke(this, state);
    }
}
