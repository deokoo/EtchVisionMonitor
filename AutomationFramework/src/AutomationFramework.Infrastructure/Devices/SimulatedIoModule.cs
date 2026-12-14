using System.Globalization;
using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;
using AutomationFramework.Core.Results;
using AutomationFramework.Core.Services;

namespace AutomationFramework.Infrastructure.Devices;

/// <summary>模拟 IO 模块，提供内存中的数字量与模拟量点</summary>
public sealed class SimulatedIoModule : DeviceBase, IIoModule
{
    private readonly object _sync = new();
    private readonly Dictionary<string, IoValue> _values = new(StringComparer.OrdinalIgnoreCase);
    private CancellationTokenSource? _simulationCts;
    private Task? _simulationTask;

    public SimulatedIoModule(DeviceConfiguration configuration, IFrameworkLogger? logger = null)
        : base(configuration, logger)
    {
        Points = BuildPoints(configuration);
        foreach (var point in Points)
        {
            _values[point.Address] = new IoValue
            {
                Id = point.Id,
                Address = point.Address,
                Type = point.Type,
                Value = point.Type is IoPointType.DigitalInput or IoPointType.DigitalOutput ? false : 0d
            };
        }
    }

    public IReadOnlyCollection<IoPoint> Points { get; }

    public event EventHandler<IoChangedEventArgs>? ValueChanged;

    /// <inheritdoc />
    public override async Task<Result> StartAsync(CancellationToken cancellationToken = default)
    {
        var result = await base.StartAsync(cancellationToken).ConfigureAwait(false);
        if (result.IsSuccess)
        {
            StartSimulation();
        }

        return result;
    }

    /// <inheritdoc />
    public override async Task<Result> StopAsync(CancellationToken cancellationToken = default)
    {
        await StopSimulationAsync().ConfigureAwait(false);
        return await base.StopAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public override async Task<Result> DisconnectAsync(CancellationToken cancellationToken = default)
    {
        await StopSimulationAsync().ConfigureAwait(false);
        return await base.DisconnectAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public override async ValueTask DisposeAsync()
    {
        await StopSimulationAsync().ConfigureAwait(false);
        await base.DisposeAsync().ConfigureAwait(false);
    }

    public Task<Result<IReadOnlyList<IoValue>>> ReadAllAsync(CancellationToken cancellationToken = default)
    {
        lock (_sync)
        {
            return Task.FromResult(Result<IReadOnlyList<IoValue>>.Ok(_values.Values.Select(Snapshot).ToList()));
        }
    }

    public Task<Result<bool>> ReadDigitalAsync(string address, CancellationToken cancellationToken = default)
    {
        var pointResult = FindPoint(address, IoPointType.DigitalInput, IoPointType.DigitalOutput);
        if (!pointResult.IsSuccess || pointResult.Value is null)
        {
            return Task.FromResult(Result<bool>.Fail(pointResult.Message, pointResult.ErrorCode));
        }

        bool value;
        lock (_sync)
        {
            var raw = _values[pointResult.Value.Address].Value;
            var boolean = raw is bool b && b;
            value = pointResult.Value.Invert ? !boolean : boolean;
        }

        return Task.FromResult(Result<bool>.Ok(value));
    }

    public Task<Result> WriteDigitalAsync(string address, bool value, CancellationToken cancellationToken = default)
    {
        var pointResult = FindPoint(address, IoPointType.DigitalOutput);
        if (!pointResult.IsSuccess || pointResult.Value is null)
        {
            return Task.FromResult(Result.Fail(pointResult.Message, pointResult.ErrorCode));
        }

        SetValue(pointResult.Value, pointResult.Value.Invert ? !value : value);
        return Task.FromResult(Result.Ok("数字量输出已写入"));
    }

    public Task<Result<double>> ReadAnalogAsync(string address, CancellationToken cancellationToken = default)
    {
        var pointResult = FindPoint(address, IoPointType.AnalogInput, IoPointType.AnalogOutput);
        if (!pointResult.IsSuccess || pointResult.Value is null)
        {
            return Task.FromResult(Result<double>.Fail(pointResult.Message, pointResult.ErrorCode));
        }

        double value;
        lock (_sync)
        {
            value = Convert.ToDouble(_values[pointResult.Value.Address].Value ?? 0d, CultureInfo.InvariantCulture);
        }

        return Task.FromResult(Result<double>.Ok(value));
    }

    public Task<Result> WriteAnalogAsync(string address, double value, CancellationToken cancellationToken = default)
    {
        var pointResult = FindPoint(address, IoPointType.AnalogOutput);
        if (!pointResult.IsSuccess || pointResult.Value is null)
        {
            return Task.FromResult(Result.Fail(pointResult.Message, pointResult.ErrorCode));
        }

        SetValue(pointResult.Value, value);
        return Task.FromResult(Result.Ok("模拟量输出已写入"));
    }

    /// <inheritdoc />
    protected override IReadOnlyDictionary<string, string?> BuildStatusDetails()
    {
        var details = new Dictionary<string, string?>(base.BuildStatusDetails());
        lock (_sync)
        {
            foreach (var point in Points)
            {
                var value = _values[point.Address].Value;
                details[point.Address] = FormatValue(value, point);
            }
        }

        return details;
    }

    private static IoValue Snapshot(IoValue value) => new()
    {
        Id = value.Id,
        Address = value.Address,
        Type = value.Type,
        Value = value.Value,
        Timestamp = value.Timestamp
    };

    private static string FormatValue(object? value, IoPoint point)
    {
        switch (value)
        {
            case bool boolean:
                return boolean ? "ON" : "OFF";
            case double number:
                {
                    var text = number.ToString("F3", CultureInfo.InvariantCulture);
                    return string.IsNullOrWhiteSpace(point.Unit) ? text : $"{text} {point.Unit}";
                }

            default:
                return value?.ToString() ?? string.Empty;
        }
    }

    private Result<IoPoint> FindPoint(string address, params IoPointType[] types)
    {
        var point = Points.FirstOrDefault(item =>
            (string.Equals(item.Id, address, StringComparison.OrdinalIgnoreCase) ||
             string.Equals(item.Address, address, StringComparison.OrdinalIgnoreCase)) &&
            types.Contains(item.Type));

        return point is null
            ? Result<IoPoint>.Fail($"未找到 IO 点 {address}", "IO_POINT_NOT_FOUND")
            : Result<IoPoint>.Ok(point);
    }

    private void SetValue(IoPoint point, object value)
    {
        IoValue previous;
        IoValue current;
        lock (_sync)
        {
            previous = _values[point.Address];
            current = new IoValue
            {
                Id = point.Id,
                Address = point.Address,
                Type = point.Type,
                Value = value,
                Timestamp = DateTimeOffset.Now
            };

            _values[point.Address] = current;
        }

        ValueChanged?.Invoke(this, new IoChangedEventArgs { Value = current, PreviousValue = previous });
    }

    /// <summary>启动后台信号模拟：数字输入交替翻转，模拟输入按正弦波动。</summary>
    private void StartSimulation()
    {
        lock (_sync)
        {
            if (_simulationCts is not null)
            {
                return;
            }

            var source = new CancellationTokenSource();
            _simulationCts = source;
            _simulationTask = Task.Run(() => SimulateAsync(source.Token));
        }
    }

    private async Task StopSimulationAsync()
    {
        Task? task;
        CancellationTokenSource? source;
        lock (_sync)
        {
            source = _simulationCts;
            task = _simulationTask;
            _simulationCts = null;
            _simulationTask = null;
        }

        if (source is null)
        {
            return;
        }

        source.Cancel();
        try
        {
            await (task ?? Task.CompletedTask).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            // 模拟循环被主动停止，属于正常结束。
        }
        finally
        {
            source.Dispose();
        }
    }

    private async Task SimulateAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMilliseconds(500));
        var tick = 0;
        try
        {
            while (await timer.WaitForNextTickAsync(cancellationToken).ConfigureAwait(false))
            {
                tick++;
                var timestamp = DateTimeOffset.Now;
                lock (_sync)
                {
                    if (!cancellationToken.IsCancellationRequested)
                    {
                        UpdateRaw("DI0", tick % 4 is 1 or 2, timestamp);
                        UpdateRaw("DI1", tick % 2 == 0, timestamp);
                        UpdateRaw("AI0", 5d + 2d * Math.Sin(tick * 0.4d), timestamp);
                    }
                }
            }
        }
        catch (OperationCanceledException)
        {
            // 停止模拟时退出循环。
        }
    }

    private void UpdateRaw(string address, object value, DateTimeOffset timestamp)
    {
        var current = _values[address];
        _values[address] = new IoValue
        {
            Id = current.Id,
            Address = current.Address,
            Type = current.Type,
            Value = value,
            Timestamp = timestamp
        };
    }

    private static IReadOnlyCollection<IoPoint> BuildPoints(DeviceConfiguration configuration)
    {
        var points = new List<IoPoint>
        {
            new() { Id = "DI0", Address = "DI0", Type = IoPointType.DigitalInput, Name = "输入 0" },
            new() { Id = "DI1", Address = "DI1", Type = IoPointType.DigitalInput, Name = "输入 1" },
            new() { Id = "DO0", Address = "DO0", Type = IoPointType.DigitalOutput, Name = "输出 0" },
            new() { Id = "DO1", Address = "DO1", Type = IoPointType.DigitalOutput, Name = "输出 1" },
            new() { Id = "AI0", Address = "AI0", Type = IoPointType.AnalogInput, Name = "模拟输入 0", Unit = "V" },
            new() { Id = "AO0", Address = "AO0", Type = IoPointType.AnalogOutput, Name = "模拟输出 0", Unit = "V" }
        };

        if (configuration.Parameters.TryGetValue("IoPoints", out var definition) && !string.IsNullOrWhiteSpace(definition))
        {
            // 扩展点：可通过 "Id:Type:Address" 分号分隔的字符串追加 IO 点。
            foreach (var item in definition.Split(';', StringSplitOptions.RemoveEmptyEntries))
            {
                var parts = item.Split(':', StringSplitOptions.TrimEntries);
                if (parts.Length < 2 || !Enum.TryParse<IoPointType>(parts[1], true, out var type))
                {
                    continue;
                }

                var id = parts[0];
                points.Add(new IoPoint { Id = id, Address = parts.Length > 2 ? parts[2] : id, Type = type });
            }
        }

        return points;
    }
}
