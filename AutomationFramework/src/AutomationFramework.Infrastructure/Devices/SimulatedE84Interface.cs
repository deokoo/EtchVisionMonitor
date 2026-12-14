using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;
using AutomationFramework.Core.Results;
using AutomationFramework.Core.Services;

namespace AutomationFramework.Infrastructure.Devices;

/// <summary>模拟 E84 接口：信号初值、搬运状态机与事件均可离线演示。</summary>
public sealed class SimulatedE84Interface : E84InterfaceBase
{
    /// <summary>构造模拟 E84 接口。</summary>
    public SimulatedE84Interface(DeviceConfiguration configuration, IFrameworkLogger? logger = null)
        : base(configuration, logger)
    {
        ApplyLocalSignals(new E84SignalSet
        {
            Ready = true,
            HoAvailable = true,
            Valid = true,
            Continue = true
        });
    }

    /// <inheritdoc />
    public override async Task<Result> ConnectAsync(CancellationToken cancellationToken = default)
    {
        var result = await base.ConnectAsync(cancellationToken).ConfigureAwait(false);
        if (result.IsSuccess)
        {
            ApplyLocalSignal(nameof(E84SignalSet.Ready), true);
            UpdateStatus(DeviceState.Idle, message: "模拟 E84 接口已连接");
        }
        return result;
    }
}
