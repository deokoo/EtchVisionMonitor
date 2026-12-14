using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Results;
using AutomationFramework.Core.Services;

namespace AutomationFramework.Infrastructure.Devices;

/// <summary>基于系统时钟的时间同步服务，同时可作为 IDevice 被注册表管理。</summary>
public sealed class SystemTimeSync : DeviceBase, ITimeSync
{
    /// <summary>构造系统时间同步服务。</summary>
    /// <param name="logger">可选框架日志器。</param>
    public SystemTimeSync(IFrameworkLogger? logger = null)
        : this(CreateDefaultConfiguration(), logger)
    {
    }

    /// <summary>使用设备配置构造时间同步服务。</summary>
    /// <param name="configuration">设备配置。</param>
    /// <param name="logger">框架日志器。</param>
    public SystemTimeSync(DeviceConfiguration configuration, IFrameworkLogger? logger)
        : base(configuration, logger)
    {
        _timeSource = configuration.GetParameter("TimeSource", "System");
    }

    private readonly string _timeSource;

    /// <inheritdoc />
    public DateTimeOffset Now => DateTimeOffset.UtcNow;

    /// <inheritdoc />
    public DateTimeOffset? LastSyncedAt { get; private set; }

    /// <inheritdoc />
    public string? TimeSource => _timeSource;

    /// <inheritdoc />
    public Task<Result<DateTimeOffset>> SyncAsync(CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromResult(Result<DateTimeOffset>.Fail("时间同步已取消", "CANCELLED"));
        }

        var now = Now;
        LastSyncedAt = now;
        UpdateStatus(message: $"时间已同步至 {_timeSource}");
        return Task.FromResult(Result<DateTimeOffset>.Ok(now, $"时间已同步至 {_timeSource}"));
    }

    /// <inheritdoc />
    protected override IReadOnlyDictionary<string, string?> BuildStatusDetails()
    {
        var details = new Dictionary<string, string?>(base.BuildStatusDetails())
        {
            ["TimeSource"] = _timeSource,
            ["LastSyncedAt"] = LastSyncedAt?.ToString("O")
        };
        return details;
    }

    private static DeviceConfiguration CreateDefaultConfiguration() => new()
    {
        Id = "system-timesync",
        Name = "系统时间同步",
        Category = DeviceCategory.TimeSync,
        Mode = DeviceMode.Simulation
    };
}
