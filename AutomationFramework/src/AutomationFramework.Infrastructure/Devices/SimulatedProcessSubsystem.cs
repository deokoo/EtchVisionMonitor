using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;
using AutomationFramework.Core.Results;
using AutomationFramework.Core.Services;

namespace AutomationFramework.Infrastructure.Devices;

/// <summary>
/// 模拟工艺子系统：覆盖射频电源、流量、真空、压力与温控的设定值读写和确定性遥测。
/// </summary>
public sealed class SimulatedProcessSubsystem : DeviceBase, IProcessSubsystem
{
    private readonly object _sync = new();
    private readonly Dictionary<string, double> _parameters = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, (double Min, double Max)> _ranges = new(StringComparer.OrdinalIgnoreCase);
    private bool _enabled;
    private int _telemetryTick;
    private int _detailTick;

    /// <summary>构造模拟工艺子系统。</summary>
    /// <param name="configuration">设备配置。</param>
    /// <param name="logger">可选框架日志器。</param>
    public SimulatedProcessSubsystem(DeviceConfiguration configuration, IFrameworkLogger? logger = null)
        : base(configuration, logger)
    {
        var typeText = configuration.GetParameter("ProcessType", nameof(ProcessSubsystemType.RfGenerator));
        Type = Enum.TryParse<ProcessSubsystemType>(typeText, true, out var parsed)
            ? parsed
            : ProcessSubsystemType.RfGenerator;
        InitializeDefaults();
    }

    /// <inheritdoc />
    public ProcessSubsystemType Type { get; }

    /// <inheritdoc />
    public async Task<Result> EnableAsync(CancellationToken cancellationToken = default)
    {
        var connected = await EnsureConnectedAsync(cancellationToken).ConfigureAwait(false);
        if (!connected.IsSuccess)
        {
            return connected;
        }

        lock (_sync)
        {
            _enabled = true;
        }
        UpdateStatus(DeviceState.Running, message: $"{Type} 已使能");
        return Result.Ok($"{Type} 已使能");
    }

    /// <inheritdoc />
    public override async Task<Result> StartAsync(CancellationToken cancellationToken = default)
    {
        var result = await base.StartAsync(cancellationToken).ConfigureAwait(false);
        if (result.IsSuccess)
        {
            // 设备启动即视为工艺子系统使能，回读值随之产生实时波动。
            lock (_sync)
            {
                _enabled = true;
            }
        }

        return result;
    }

    /// <inheritdoc />
    public override async Task<Result> StopAsync(CancellationToken cancellationToken = default)
    {
        var disable = await DisableAsync(cancellationToken).ConfigureAwait(false);
        if (!disable.IsSuccess)
        {
            return disable;
        }

        return await base.StopAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public Task<Result> DisableAsync(CancellationToken cancellationToken = default)
    {
        lock (_sync)
        {
            _enabled = false;
            foreach (var key in _parameters.Keys.ToArray())
            {
                if (!key.Equals("Setpoint", StringComparison.OrdinalIgnoreCase) &&
                    !key.Equals("Target", StringComparison.OrdinalIgnoreCase))
                {
                    _parameters[key] = 0;
                }
            }
        }
        UpdateStatus(DeviceState.Idle, message: $"{Type} 已禁用");
        return Task.FromResult(Result.Ok($"{Type} 已禁用"));
    }

    /// <inheritdoc />
    public Task<Result> SetParameterAsync(
        string name,
        double value,
        CancellationToken cancellationToken = default)
    {
        if (cancellationToken.IsCancellationRequested)
        {
            return Task.FromResult(Result.Fail("设置工艺参数已取消", "CANCELLED"));
        }

        if (string.IsNullOrWhiteSpace(name))
        {
            return Task.FromResult(Result.Fail("参数名称不能为空", "INVALID_PARAMETER"));
        }

        if (double.IsNaN(value) || double.IsInfinity(value))
        {
            return Task.FromResult(Result.Fail($"参数 {name} 的值无效", "INVALID_VALUE"));
        }

        var (min, max) = GetRange(name);
        var clamped = Math.Clamp(value, min, max);
        lock (_sync)
        {
            _parameters[name] = clamped;
        }
        UpdateStatus(message: $"参数 {name} 已设置为 {clamped:G}");
        return Task.FromResult(Result.Ok($"参数 {name} 已设置为 {clamped:G}"));
    }

    /// <inheritdoc />
    public Task<Result<double>> ReadParameterAsync(string name, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return Task.FromResult(Result<double>.Fail("参数名称不能为空", "INVALID_PARAMETER"));
        }

        lock (_sync)
        {
            return _parameters.TryGetValue(name, out var value)
                ? Task.FromResult(Result<double>.Ok(value, $"参数 {name} 读取成功"))
                : Task.FromResult(Result<double>.Fail($"参数 {name} 不存在", "PARAMETER_NOT_FOUND"));
        }
    }

    /// <inheritdoc />
    public Task<Result<ProcessTelemetry>> ReadTelemetryAsync(CancellationToken cancellationToken = default)
    {
        var values = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
        lock (_sync)
        {
            values["Enabled"] = _enabled ? 1d : 0d;
            var tick = ++_telemetryTick;
            var index = 0;
            foreach (var pair in _parameters)
            {
                values[pair.Key] = pair.Value;
                var amplitude = Math.Max(0.01, Math.Abs(pair.Value) * 0.01);
                var jitter = Math.Sin(tick * 0.37 + index++ * 1.13) * amplitude;
                values[pair.Key + ".Readback"] = _enabled ? pair.Value + jitter : 0d;
            }
        }

        var telemetry = new ProcessTelemetry
        {
            SubsystemId = Id,
            Timestamp = DateTimeOffset.Now,
            Values = values
        };
        return Task.FromResult(Result<ProcessTelemetry>.Ok(telemetry, "遥测读取成功"));
    }

    /// <inheritdoc />
    protected override IReadOnlyDictionary<string, string?> BuildStatusDetails()
    {
        var details = new Dictionary<string, string?>(base.BuildStatusDetails())
        {
            ["ProcessType"] = Type.ToString()
        };
        lock (_sync)
        {
            details["Enabled"] = _enabled.ToString();
            var tick = ++_detailTick;
            var index = 0;
            foreach (var pair in _parameters)
            {
                details[pair.Key] = pair.Value.ToString("G", System.Globalization.CultureInfo.InvariantCulture);
                var amplitude = Math.Max(0.01, Math.Abs(pair.Value) * 0.01);
                var jitter = Math.Sin(tick * 0.37 + index++ * 1.13) * amplitude;
                details[pair.Key + ".Readback"] = _enabled
                    ? (pair.Value + jitter).ToString("F3", System.Globalization.CultureInfo.InvariantCulture)
                    : "0";
            }
        }
        return details;
    }

    private void InitializeDefaults()
    {
        var defaults = Type switch
        {
            ProcessSubsystemType.MassFlowController => new[]
            {
                ("Setpoint", 100d), ("Flow", 0d), ("Valve", 0d)
            },
            ProcessSubsystemType.VacuumPump => new[]
            {
                ("Setpoint", 50d), ("Speed", 0d), ("Load", 0d)
            },
            ProcessSubsystemType.PressureGauge => new[]
            {
                ("Setpoint", 1d), ("Pressure", 0d), ("IonCurrent", 0d)
            },
            ProcessSubsystemType.TemperatureController => new[]
            {
                ("Setpoint", 25d), ("Temperature", 25d), ("HeaterPower", 0d)
            },
            _ => new[]
            {
                ("Setpoint", 100d), ("Power", 0d), ("ForwardPower", 0d), ("ReflectedPower", 0d)
            }
        };

        foreach (var (name, value) in defaults)
        {
            _parameters[name] = value;
            var min = Configuration.GetDouble($"Parameter.{name}.Min", 0d);
            var max = Configuration.GetDouble($"Parameter.{name}.Max", Math.Max(100d, value));
            _ranges[name] = min < max ? (min, max) : (min, min + 1);
        }

        foreach (var pair in Configuration.Parameters)
        {
            if (!pair.Key.StartsWith("Parameter.", StringComparison.OrdinalIgnoreCase) ||
                pair.Key.EndsWith(".Min", StringComparison.OrdinalIgnoreCase) ||
                pair.Key.EndsWith(".Max", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            var name = pair.Key["Parameter.".Length..];
            if (double.TryParse(pair.Value, System.Globalization.NumberStyles.Float,
                    System.Globalization.CultureInfo.InvariantCulture, out var configured))
            {
                _parameters[name] = configured;
            }
            _ranges[name] = GetRange(name);
        }
    }

    private (double Min, double Max) GetRange(string name)
    {
        lock (_sync)
        {
            if (_ranges.TryGetValue(name, out var range))
            {
                return range;
            }
        }

        var min = Configuration.GetDouble($"Parameter.{name}.Min", -100000d);
        var max = Configuration.GetDouble($"Parameter.{name}.Max", 100000d);
        var normalized = min < max ? (min, max) : (min, min + 1);
        lock (_sync)
        {
            _ranges[name] = normalized;
        }
        return normalized;
    }

    private async Task<Result> EnsureConnectedAsync(CancellationToken cancellationToken)
    {
        if (ConnectionState == DeviceConnectionState.Connected)
        {
            return Result.Ok();
        }

        if (Mode != DeviceMode.Simulation || ConnectionState == DeviceConnectionState.Fault)
        {
            return Result.Fail("工艺子系统未连接", "NOT_CONNECTED");
        }

        return await ConnectAsync(cancellationToken).ConfigureAwait(false);
    }
}
