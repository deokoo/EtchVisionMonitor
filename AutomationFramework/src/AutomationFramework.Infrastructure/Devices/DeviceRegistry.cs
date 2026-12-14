using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;
using AutomationFramework.Core.Results;
using AutomationFramework.Core.Services;

namespace AutomationFramework.Infrastructure.Devices;

/// <summary>设备注册表，负责设备生命周期索引、查询与状态事件转发。</summary>
public sealed class DeviceRegistry : IDeviceRegistry
{
    private readonly object _sync = new();
    private readonly Dictionary<string, IDevice> _devices = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, EventHandler<DeviceStatusChangedEventArgs>> _statusHandlers =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly IFrameworkLogger? _logger;

    /// <summary>构造设备注册表。</summary>
    /// <param name="logger">可选框架日志器。</param>
    public DeviceRegistry(IFrameworkLogger? logger = null) => _logger = logger;

    /// <inheritdoc />
    public IReadOnlyCollection<IDevice> Devices
    {
        get
        {
            lock (_sync)
            {
                return _devices.Values.ToArray();
            }
        }
    }

    /// <inheritdoc />
    public event EventHandler<DeviceStatusChangedEventArgs>? DeviceStatusChanged;

    /// <inheritdoc />
    public Task<Result> RegisterAsync(IDevice device, CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromResult(Result.Fail("注册设备已取消", "CANCELLED"));
        }

        if (device is null || string.IsNullOrWhiteSpace(device.Id))
        {
            return Task.FromResult(Result.Fail("设备或设备 Id 不能为空", "INVALID_DEVICE"));
        }

        EventHandler<DeviceStatusChangedEventArgs> handler = OnDeviceStatusChanged;
        lock (_sync)
        {
            if (_devices.ContainsKey(device.Id))
            {
                return Task.FromResult(Result.Fail($"设备 {device.Id} 已注册", "DUPLICATE_DEVICE"));
            }
            _devices[device.Id] = device;
            _statusHandlers[device.Id] = handler;
            device.StatusChanged += handler;
        }

        _logger?.Log(LogLevel.Information, $"设备 {device.Id} 已注册", null, null, nameof(DeviceRegistry));
        return Task.FromResult(Result.Ok($"设备 {device.Id} 已注册"));
    }

    /// <inheritdoc />
    public Task<Result> UnregisterAsync(string deviceId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(deviceId))
        {
            return Task.FromResult(Result.Fail("设备 Id 不能为空", "INVALID_DEVICE_ID"));
        }

        lock (_sync)
        {
            if (!_devices.Remove(deviceId, out var device))
            {
                return Task.FromResult(Result.Fail($"设备 {deviceId} 未注册", "DEVICE_NOT_FOUND"));
            }

            if (_statusHandlers.Remove(deviceId, out var handler))
            {
                device.StatusChanged -= handler;
            }
        }

        _logger?.Log(LogLevel.Information, $"设备 {deviceId} 已注销", null, null, nameof(DeviceRegistry));
        return Task.FromResult(Result.Ok($"设备 {deviceId} 已注销"));
    }

    /// <inheritdoc />
    public Task<Result<IDevice>> GetAsync(string deviceId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(deviceId))
        {
            return Task.FromResult(Result<IDevice>.Fail("设备 Id 不能为空", "INVALID_DEVICE_ID"));
        }

        lock (_sync)
        {
            return _devices.TryGetValue(deviceId, out var device)
                ? Task.FromResult(Result<IDevice>.Ok(device, $"已找到设备 {deviceId}"))
                : Task.FromResult(Result<IDevice>.Fail($"设备 {deviceId} 未注册", "DEVICE_NOT_FOUND"));
        }
    }

    /// <inheritdoc />
    public async Task<Result<TDevice>> GetAsync<TDevice>(
        string deviceId,
        CancellationToken cancellationToken = default) where TDevice : class, IDevice
    {
        var result = await GetAsync(deviceId, cancellationToken).ConfigureAwait(false);
        if (!result.IsSuccess)
        {
            return Result<TDevice>.Fail(result.Message, result.ErrorCode);
        }

        return result.Value is TDevice typed
            ? Result<TDevice>.Ok(typed, $"已找到设备 {deviceId}")
            : Result<TDevice>.Fail($"设备 {deviceId} 不是 {typeof(TDevice).Name}", "TYPE_MISMATCH");
    }

    /// <inheritdoc />
    public Task<Result<IReadOnlyCollection<IDevice>>> GetByCategoryAsync(
        DeviceCategory category,
        CancellationToken cancellationToken = default)
    {
        IDevice[] matches;
        lock (_sync)
        {
            matches = _devices.Values.Where(device => device.Category == category).ToArray();
        }
        return Task.FromResult(Result<IReadOnlyCollection<IDevice>>.Ok(
            matches,
            $"分类 {category} 共找到 {matches.Length} 个设备"));
    }

    /// <inheritdoc />
    public async Task<Result<IReadOnlyList<DeviceStatus>>> GetAllStatusAsync(
        CancellationToken cancellationToken = default)
    {
        IDevice[] snapshot;
        lock (_sync)
        {
            snapshot = _devices.Values.ToArray();
        }

        var statuses = new List<DeviceStatus>(snapshot.Length);
        foreach (var device in snapshot)
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return Result<IReadOnlyList<DeviceStatus>>.Fail("获取设备状态已取消", "CANCELLED");
            }

            var result = await device.GetStatusAsync(cancellationToken).ConfigureAwait(false);
            if (!result.IsSuccess || result.Value is null)
            {
                return Result<IReadOnlyList<DeviceStatus>>.Fail(
                    $"设备 {device.Id} 状态读取失败：{result.Message}",
                    string.IsNullOrWhiteSpace(result.ErrorCode) ? "STATUS_FAILED" : result.ErrorCode);
            }
            statuses.Add(result.Value);
        }

        return Result<IReadOnlyList<DeviceStatus>>.Ok(statuses, $"已获取 {statuses.Count} 个设备状态");
    }

    private void OnDeviceStatusChanged(object? sender, DeviceStatusChangedEventArgs args) =>
        DeviceStatusChanged?.Invoke(sender ?? this, args);
}
