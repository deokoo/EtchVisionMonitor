using System.Globalization;
using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Results;
using AutomationFramework.Core.Services;

namespace AutomationFramework.Infrastructure.Communication;

/// <summary>
/// 完全内存化的模拟 PLC 客户端，无需任何硬件即可演示全部读写接口。
/// 地址大小写不敏感；读写值保存在字典中，未写入的地址返回类型默认值。
/// </summary>
public sealed class SimulatedPlcClient : PlcClientBase
{
    // 模拟 PLC 自带的演示数据点：启动后由后台循环刷新，无需任何硬件即可观察实时数据。
    private static readonly string[] SimulatedPoints = { "M0", "D100", "D101", "D102", "D103", "D200", "D201" };

    private readonly Dictionary<string, object> _values = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _sync = new();
    private CancellationTokenSource? _simulationCts;
    private Task? _simulationTask;

    /// <summary>创建模拟 PLC 客户端。</summary>
    public SimulatedPlcClient(DeviceConfiguration configuration, IFrameworkLogger? logger = null)
        : base(configuration, logger)
    {
        lock (_sync)
        {
            _values["M0"] = false;
            _values["D100"] = (ushort)0;
            _values["D101"] = 22.5f;
            _values["D102"] = 101.3f;
            _values["D103"] = (ushort)1;
            _values["D200"] = 1200f;
            _values["D201"] = 0f;
        }
    }

    /// <inheritdoc/>
    public override async Task<Result> StartAsync(CancellationToken cancellationToken = default)
    {
        var result = await base.StartAsync(cancellationToken).ConfigureAwait(false);
        if (result.IsSuccess)
        {
            StartSimulation();
        }

        return result;
    }

    /// <inheritdoc/>
    public override async Task<Result> StopAsync(CancellationToken cancellationToken = default)
    {
        await StopSimulationAsync().ConfigureAwait(false);
        return await base.StopAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public override async Task<Result> DisconnectAsync(CancellationToken cancellationToken = default)
    {
        await StopSimulationAsync().ConfigureAwait(false);
        return await base.DisconnectAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    protected override async ValueTask DisposeCoreAsync()
    {
        await StopSimulationAsync().ConfigureAwait(false);
    }

    /// <inheritdoc/>
    protected override IReadOnlyDictionary<string, string?> BuildStatusDetails()
    {
        var details = new Dictionary<string, string?>(base.BuildStatusDetails());
        lock (_sync)
        {
            foreach (var address in SimulatedPoints)
            {
                details[address] = _values.TryGetValue(address, out var value) ? FormatValue(value) : string.Empty;
            }
        }

        return details;
    }

    private void StartSimulation()
    {
        if (_simulationCts is not null)
        {
            return;
        }

        var source = new CancellationTokenSource();
        _simulationCts = source;
        _simulationTask = Task.Run(() => SimulateAsync(source.Token));
    }

    private async Task StopSimulationAsync()
    {
        var source = Interlocked.Exchange(ref _simulationCts, null);
        if (source is null)
        {
            return;
        }

        source.Cancel();
        try
        {
            await (_simulationTask ?? Task.CompletedTask).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // 模拟循环被主动停止，属于正常结束。
        }
        finally
        {
            _simulationTask = null;
        }

        lock (_sync)
        {
            _values["M0"] = false;
        }
    }

    /// <summary>后台模拟循环：刷新心跳、温度、压力与转速等演示数据点。</summary>
    private async Task SimulateAsync(CancellationToken cancellationToken)
    {
        var tick = 0;
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(500));
        try
        {
            lock (_sync)
            {
                _values["M0"] = true;
            }

            while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
            {
                tick++;
                lock (_sync)
                {
                    _values["D100"] = (ushort)(tick % ushort.MaxValue);
                    _values["D101"] = 22.5f + (float)(3d * Math.Sin(tick * 0.2d));
                    _values["D102"] = 101.3f + (float)(0.4d * Math.Sin(tick * 0.7d));
                    _values["D201"] = (float)(_values["D200"]) + (float)(15d * Math.Sin(tick * 0.5d));
                }
            }
        }
        catch (OperationCanceledException)
        {
            // 停止模拟时退出循环。
        }
    }

    private static string FormatValue(object value) => value switch
    {
        bool boolean => boolean ? "ON" : "OFF",
        float number => number.ToString("F2", CultureInfo.InvariantCulture),
        double number => number.ToString("F2", CultureInfo.InvariantCulture),
        _ => value.ToString() ?? string.Empty
    };

    /// <inheritdoc/>
    public override CommunicationProtocol Protocol =>
        Configuration.Channel?.Protocol ?? CommunicationProtocol.Custom;

    /// <inheritdoc/>
    public override Task<Result<bool>> ReadBitAsync(string address, CancellationToken cancellationToken = default) =>
        Task.FromResult(Result<bool>.Ok(GetValue<bool>(address)));

    /// <inheritdoc/>
    public override Task<Result<short>> ReadInt16Async(string address, CancellationToken cancellationToken = default) =>
        Task.FromResult(Result<short>.Ok(GetValue<short>(address)));

    /// <inheritdoc/>
    public override Task<Result<ushort>> ReadUInt16Async(string address, CancellationToken cancellationToken = default) =>
        Task.FromResult(Result<ushort>.Ok(GetValue<ushort>(address)));

    /// <inheritdoc/>
    public override Task<Result<int>> ReadInt32Async(string address, CancellationToken cancellationToken = default) =>
        Task.FromResult(Result<int>.Ok(GetValue<int>(address)));

    /// <inheritdoc/>
    public override Task<Result<uint>> ReadUInt32Async(string address, CancellationToken cancellationToken = default) =>
        Task.FromResult(Result<uint>.Ok(GetValue<uint>(address)));

    /// <inheritdoc/>
    public override Task<Result<float>> ReadFloatAsync(string address, CancellationToken cancellationToken = default) =>
        Task.FromResult(Result<float>.Ok(GetValue<float>(address)));

    /// <inheritdoc/>
    public override Task<Result<double>> ReadDoubleAsync(string address, CancellationToken cancellationToken = default) =>
        Task.FromResult(Result<double>.Ok(GetValue<double>(address)));

    /// <inheritdoc/>
    public override Task<Result<string>> ReadStringAsync(
        string address, int length, CancellationToken cancellationToken = default)
    {
        string value = GetValue<string>(address);
        if (value.Length > Math.Max(0, length))
        {
            value = value.Substring(0, Math.Max(0, length));
        }

        return Task.FromResult(Result<string>.Ok(value));
    }

    /// <inheritdoc/>
    public override Task<Result> WriteBitAsync(
        string address, bool value, CancellationToken cancellationToken = default) =>
        SetValue(address, value);

    /// <inheritdoc/>
    public override Task<Result> WriteInt16Async(
        string address, short value, CancellationToken cancellationToken = default) =>
        SetValue(address, value);

    /// <inheritdoc/>
    public override Task<Result> WriteUInt16Async(
        string address, ushort value, CancellationToken cancellationToken = default) =>
        SetValue(address, value);

    /// <inheritdoc/>
    public override Task<Result> WriteInt32Async(
        string address, int value, CancellationToken cancellationToken = default) =>
        SetValue(address, value);

    /// <inheritdoc/>
    public override Task<Result> WriteUInt32Async(
        string address, uint value, CancellationToken cancellationToken = default) =>
        SetValue(address, value);

    /// <inheritdoc/>
    public override Task<Result> WriteFloatAsync(
        string address, float value, CancellationToken cancellationToken = default) =>
        SetValue(address, value);

    /// <inheritdoc/>
    public override Task<Result> WriteDoubleAsync(
        string address, double value, CancellationToken cancellationToken = default) =>
        SetValue(address, value);

    /// <inheritdoc/>
    public override Task<Result> WriteStringAsync(
        string address, string value, CancellationToken cancellationToken = default) =>
        SetValue(address, value ?? string.Empty);

    private T GetValue<T>(string address)
    {
        lock (_sync)
        {
            if (string.IsNullOrWhiteSpace(address))
            {
                return default!;
            }

            if (!_values.TryGetValue(address, out object? value))
            {
                string seed = Configuration.GetParameter($"Simulated.{address}");
                if (!string.IsNullOrWhiteSpace(seed))
                {
                    try
                    {
                        value = ConvertSeed(seed, typeof(T));
                        _values[address] = value!;
                    }
                    catch (Exception)
                    {
                        value = null;
                    }
                }
            }

            if (value is null)
            {
                return default!;
            }

            if (value is T typed)
            {
                return typed;
            }

            try
            {
                return (T)Convert.ChangeType(value, typeof(T), CultureInfo.InvariantCulture);
            }
            catch (Exception)
            {
                return default!;
            }
        }
    }

    private Task<Result> SetValue(string address, object value)
    {
        if (string.IsNullOrWhiteSpace(address))
        {
            return Task.FromResult(Result.Fail("模拟 PLC 地址不能为空", "InvalidAddress"));
        }

        lock (_sync)
        {
            _values[address] = value;
        }

        return Task.FromResult(Result.Ok());
    }

    private static object ConvertSeed(string seed, Type targetType)
    {
        if (targetType == typeof(string))
        {
            return seed;
        }

        if (targetType == typeof(bool))
        {
            return bool.TryParse(seed, out bool result) && result;
        }

        return Convert.ChangeType(seed, targetType, CultureInfo.InvariantCulture);
    }
}
