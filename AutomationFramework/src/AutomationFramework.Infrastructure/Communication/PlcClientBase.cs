using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;
using AutomationFramework.Core.Results;
using AutomationFramework.Core.Services;

namespace AutomationFramework.Infrastructure.Communication;

/// <summary>
/// PLC 客户端公共基类：统一实现设备状态、事件、生命周期以及基于寄存器的数据读写组合逻辑。
/// 派生类只需实现协议相关的核心读写原语，或重写具体的强类型读写方法。
/// </summary>
public abstract class PlcClientBase : IPlcClient, IRuntimeModeDevice
{
    private readonly IFrameworkLogger? _logger;
    private bool _disposed;

    /// <summary>使用设备配置创建 PLC 客户端。</summary>
    protected PlcClientBase(DeviceConfiguration configuration, IFrameworkLogger? logger = null)
    {
        Configuration = configuration ?? new DeviceConfiguration();
        Id = string.IsNullOrWhiteSpace(Configuration.Id) ? GetType().Name : Configuration.Id;
        Name = string.IsNullOrWhiteSpace(Configuration.Name) ? Id : Configuration.Name;
        Category = Configuration.Category == DeviceCategory.Generic ? DeviceCategory.Plc : Configuration.Category;
        Mode = Configuration.Mode;
        _logger = logger;
    }

    /// <inheritdoc/>
    public string Id { get; }

    /// <inheritdoc/>
    public string Name { get; }

    /// <inheritdoc/>
    public DeviceCategory Category { get; }

    /// <inheritdoc/>
    public DeviceMode Mode { get; private set; }

    /// <summary>由工厂应用运行时模式覆盖，并通知界面刷新模式显示。</summary>
    public void ApplyMode(DeviceMode mode)
    {
        if (Mode == mode)
        {
            return;
        }

        Mode = mode;
        RaiseStatusChanged();
    }

    /// <inheritdoc/>
    public DeviceState State { get; private set; } = DeviceState.Unknown;

    /// <inheritdoc/>
    public DeviceConnectionState ConnectionState { get; private set; } = DeviceConnectionState.NotInitialized;

    /// <inheritdoc/>
    public bool IsHealthy => ConnectionState == DeviceConnectionState.Connected &&
                             State is not (DeviceState.Error or DeviceState.Alarm or DeviceState.EmergencyStop);

    /// <inheritdoc/>
    public DeviceConfiguration Configuration { get; }

    /// <inheritdoc/>
    public abstract CommunicationProtocol Protocol { get; }

    /// <inheritdoc/>
    public event EventHandler<DeviceStatusChangedEventArgs>? StatusChanged;

    /// <summary>记录日志（不抛出异常）。</summary>
    protected void Log(LogLevel level, string message, Exception? exception = null) =>
        _logger?.Log(level, message, exception, source: GetType().Name);

    /// <summary>记录失败并返回失败结果。</summary>
    protected Result Fail(string operation, string message, string errorCode = "")
    {
        string fullMessage = $"{GetType().Name}.{operation}：{message}";
        Log(LogLevel.Error, fullMessage);
        return Result.Fail(fullMessage, errorCode);
    }

    /// <summary>记录异常并返回泛型失败结果。</summary>
    protected Result<T> Fail<T>(string operation, Exception exception)
    {
        string message = $"{GetType().Name}.{operation}失败：{exception.Message}";
        Log(LogLevel.Error, message, exception);
        return Result<T>.Fail(message, exception.GetType().Name);
    }

    /// <summary>记录错误文本并返回失败结果。</summary>
    protected Result<T> Fail<T>(string operation, string message, string errorCode = "")
    {
        string fullMessage = $"{GetType().Name}.{operation}：{message}";
        Log(LogLevel.Error, fullMessage);
        return Result<T>.Fail(fullMessage, errorCode);
    }

    /// <summary>执行操作并把未处理异常转换为 Result.Fail。</summary>
    protected async Task<Result<T>> GuardAsync<T>(string operation, Func<Task<Result<T>>> action)
    {
        try
        {
            return await action().ConfigureAwait(false);
        }
        catch (OperationCanceledException ex)
        {
            return Fail<T>(operation, ex);
        }
        catch (Exception ex)
        {
            return Fail<T>(operation, ex);
        }
    }

    /// <summary>执行无返回值操作并把未处理异常转换为 Result.Fail。</summary>
    protected async Task<Result> GuardAsync(string operation, Func<Task<Result>> action)
    {
        try
        {
            return await action().ConfigureAwait(false);
        }
        catch (OperationCanceledException ex)
        {
            Log(LogLevel.Warning, $"{GetType().Name}.{operation}已取消：{ex.Message}", ex);
            return Result.Fail($"{GetType().Name}.{operation}已取消：{ex.Message}", nameof(OperationCanceledException));
        }
        catch (Exception ex)
        {
            string message = $"{GetType().Name}.{operation}失败：{ex.Message}";
            Log(LogLevel.Error, message, ex);
            return Result.Fail(message, ex.GetType().Name);
        }
    }

    /// <inheritdoc/>
    public virtual Task<Result> InitializeAsync(CancellationToken cancellationToken = default)
    {
        if (_disposed)
        {
            return Task.FromResult(Fail(nameof(InitializeAsync), "客户端已释放"));
        }

        ConnectionState = DeviceConnectionState.Disconnected;
        State = DeviceState.Idle;
        RaiseStatusChanged();
        return Task.FromResult(Result.Ok());
    }

    /// <inheritdoc/>
    public virtual async Task<Result> ConnectAsync(CancellationToken cancellationToken = default)
    {
        if (_disposed)
        {
            return Fail(nameof(ConnectAsync), "客户端已释放");
        }

        ConnectionState = DeviceConnectionState.Connecting;
        RaiseStatusChanged();

        Result result = await GuardAsync(nameof(ConnectCoreAsync), () => ConnectCoreAsync(cancellationToken))
            .ConfigureAwait(false);
        if (!result.IsSuccess)
        {
            ConnectionState = DeviceConnectionState.Fault;
            State = DeviceState.Error;
            RaiseStatusChanged();
            return result;
        }

        ConnectionState = DeviceConnectionState.Connected;
        State = DeviceState.Idle;
        RaiseStatusChanged();
        Log(LogLevel.Information, $"{Name} 已连接（{Protocol}）");
        return Result.Ok();
    }

    /// <inheritdoc/>
    public virtual async Task<Result> DisconnectAsync(CancellationToken cancellationToken = default)
    {
        if (ConnectionState is DeviceConnectionState.Disconnected or DeviceConnectionState.NotInitialized)
        {
            ConnectionState = DeviceConnectionState.Disconnected;
            return Result.Ok();
        }

        Result result = await GuardAsync(nameof(DisconnectCoreAsync), () => DisconnectCoreAsync(cancellationToken))
            .ConfigureAwait(false);
        ConnectionState = DeviceConnectionState.Disconnected;
        State = DeviceState.Idle;
        RaiseStatusChanged();
        return result;
    }

    /// <inheritdoc/>
    public virtual Task<Result> StartAsync(CancellationToken cancellationToken = default)
    {
        if (ConnectionState != DeviceConnectionState.Connected)
        {
            return Task.FromResult(Fail(nameof(StartAsync), "设备尚未连接"));
        }

        State = DeviceState.Running;
        RaiseStatusChanged();
        return Task.FromResult(Result.Ok());
    }

    /// <inheritdoc/>
    public virtual Task<Result> StopAsync(CancellationToken cancellationToken = default)
    {
        State = DeviceState.Idle;
        RaiseStatusChanged();
        return Task.FromResult(Result.Ok());
    }

    /// <inheritdoc/>
    public virtual Task<Result<DeviceStatus>> GetStatusAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(Result<DeviceStatus>.Ok(BuildStatus()));

    /// <inheritdoc/>
    public virtual async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        try
        {
            await DisconnectAsync().ConfigureAwait(false);
            await DisposeCoreAsync().ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            Log(LogLevel.Warning, $"{GetType().Name} 释放资源时出错：{ex.Message}", ex);
        }
        finally
        {
            _disposed = true;
        }
    }

    /// <summary>协议连接实现，默认无需额外动作。</summary>
    protected virtual Task<Result> ConnectCoreAsync(CancellationToken cancellationToken) => Task.FromResult(Result.Ok());

    /// <summary>协议断开实现，默认无需额外动作。</summary>
    protected virtual Task<Result> DisconnectCoreAsync(CancellationToken cancellationToken) => Task.FromResult(Result.Ok());

    /// <summary>释放协议资源。</summary>
    protected virtual ValueTask DisposeCoreAsync() => ValueTask.CompletedTask;

    /// <summary>读取单个位的核心实现。</summary>
    protected virtual Task<Result<bool>> ReadBitCoreAsync(string address, CancellationToken cancellationToken) =>
        Task.FromResult(Result<bool>.Fail("当前客户端不支持位读取"));

    /// <summary>读取连续 16 位寄存器的核心实现。</summary>
    protected virtual Task<Result<ushort[]>> ReadRegistersCoreAsync(string address, int count, CancellationToken cancellationToken) =>
        Task.FromResult(Result<ushort[]>.Fail("当前客户端不支持寄存器读取"));

    /// <summary>写入单个位的核心实现。</summary>
    protected virtual Task<Result> WriteBitCoreAsync(string address, bool value, CancellationToken cancellationToken) =>
        Task.FromResult(Fail(nameof(WriteBitCoreAsync), "当前客户端不支持位写入"));

    /// <summary>写入连续 16 位寄存器的核心实现。</summary>
    protected virtual Task<Result> WriteRegistersCoreAsync(string address, ushort[] values, CancellationToken cancellationToken) =>
        Task.FromResult(Fail(nameof(WriteRegistersCoreAsync), "当前客户端不支持寄存器写入"));

    /// <inheritdoc/>
    public virtual Task<Result<bool>> ReadBitAsync(string address, CancellationToken cancellationToken = default) =>
        GuardAsync(nameof(ReadBitAsync), () => ReadBitCoreAsync(address, cancellationToken));

    /// <inheritdoc/>
    public virtual async Task<Result<short>> ReadInt16Async(string address, CancellationToken cancellationToken = default)
    {
        Result<ushort[]> result = await ReadRegisterBlockAsync(nameof(ReadInt16Async), address, 1, cancellationToken)
            .ConfigureAwait(false);
        return result.IsSuccess
            ? Result<short>.Ok(PlcValueConverter.ToInt16(result.Value!))
            : Result<short>.Fail(result.Message, result.ErrorCode);
    }

    /// <inheritdoc/>
    public virtual async Task<Result<ushort>> ReadUInt16Async(string address, CancellationToken cancellationToken = default)
    {
        Result<ushort[]> result = await ReadRegisterBlockAsync(nameof(ReadUInt16Async), address, 1, cancellationToken)
            .ConfigureAwait(false);
        return result.IsSuccess
            ? Result<ushort>.Ok(PlcValueConverter.ToUInt16(result.Value!))
            : Result<ushort>.Fail(result.Message, result.ErrorCode);
    }

    /// <inheritdoc/>
    public virtual async Task<Result<int>> ReadInt32Async(string address, CancellationToken cancellationToken = default)
    {
        Result<ushort[]> result = await ReadRegisterBlockAsync(nameof(ReadInt32Async), address, 2, cancellationToken)
            .ConfigureAwait(false);
        return result.IsSuccess
            ? Result<int>.Ok(PlcValueConverter.ToInt32(result.Value!))
            : Result<int>.Fail(result.Message, result.ErrorCode);
    }

    /// <inheritdoc/>
    public virtual async Task<Result<uint>> ReadUInt32Async(string address, CancellationToken cancellationToken = default)
    {
        Result<ushort[]> result = await ReadRegisterBlockAsync(nameof(ReadUInt32Async), address, 2, cancellationToken)
            .ConfigureAwait(false);
        return result.IsSuccess
            ? Result<uint>.Ok(PlcValueConverter.ToUInt32(result.Value!))
            : Result<uint>.Fail(result.Message, result.ErrorCode);
    }

    /// <inheritdoc/>
    public virtual async Task<Result<float>> ReadFloatAsync(string address, CancellationToken cancellationToken = default)
    {
        Result<ushort[]> result = await ReadRegisterBlockAsync(nameof(ReadFloatAsync), address, 2, cancellationToken)
            .ConfigureAwait(false);
        return result.IsSuccess
            ? Result<float>.Ok(PlcValueConverter.ToFloat(result.Value!))
            : Result<float>.Fail(result.Message, result.ErrorCode);
    }

    /// <inheritdoc/>
    public virtual async Task<Result<double>> ReadDoubleAsync(string address, CancellationToken cancellationToken = default)
    {
        Result<ushort[]> result = await ReadRegisterBlockAsync(nameof(ReadDoubleAsync), address, 4, cancellationToken)
            .ConfigureAwait(false);
        return result.IsSuccess
            ? Result<double>.Ok(PlcValueConverter.ToDouble(result.Value!))
            : Result<double>.Fail(result.Message, result.ErrorCode);
    }

    /// <inheritdoc/>
    public virtual async Task<Result<string>> ReadStringAsync(string address, int length, CancellationToken cancellationToken = default)
    {
        int registerCount = Math.Max(1, (length + 1) / 2);
        Result<ushort[]> result = await ReadRegisterBlockAsync(nameof(ReadStringAsync), address, registerCount, cancellationToken)
            .ConfigureAwait(false);
        return result.IsSuccess
            ? Result<string>.Ok(PlcValueConverter.ToStringValue(result.Value!, length))
            : Result<string>.Fail(result.Message, result.ErrorCode);
    }

    /// <inheritdoc/>
    public virtual async Task<Result<IReadOnlyList<PlcTagValue>>> ReadTagsAsync(
        IEnumerable<PlcTag> tags, CancellationToken cancellationToken = default)
    {
        var values = new List<PlcTagValue>();
        foreach (PlcTag tag in tags)
        {
            Result<object?> result = await ReadTagValueAsync(tag, cancellationToken).ConfigureAwait(false);
            if (!result.IsSuccess)
            {
                return Result<IReadOnlyList<PlcTagValue>>.Fail(result.Message, result.ErrorCode);
            }

            values.Add(new PlcTagValue { Tag = tag, Value = result.Value, QualityGood = true });
        }

        return Result<IReadOnlyList<PlcTagValue>>.Ok(values);
    }

    /// <inheritdoc/>
    public virtual Task<Result> WriteBitAsync(string address, bool value, CancellationToken cancellationToken = default) =>
        GuardAsync(nameof(WriteBitAsync), () => WriteBitCoreAsync(address, value, cancellationToken));

    /// <inheritdoc/>
    public virtual Task<Result> WriteInt16Async(string address, short value, CancellationToken cancellationToken = default) =>
        WriteRegistersAsync(nameof(WriteInt16Async), address, PlcValueConverter.FromInt16(value), cancellationToken);

    /// <inheritdoc/>
    public virtual Task<Result> WriteUInt16Async(string address, ushort value, CancellationToken cancellationToken = default) =>
        WriteRegistersAsync(nameof(WriteUInt16Async), address, PlcValueConverter.FromUInt16(value), cancellationToken);

    /// <inheritdoc/>
    public virtual Task<Result> WriteInt32Async(string address, int value, CancellationToken cancellationToken = default) =>
        WriteRegistersAsync(nameof(WriteInt32Async), address, PlcValueConverter.FromInt32(value), cancellationToken);

    /// <inheritdoc/>
    public virtual Task<Result> WriteUInt32Async(string address, uint value, CancellationToken cancellationToken = default) =>
        WriteRegistersAsync(nameof(WriteUInt32Async), address, PlcValueConverter.FromUInt32(value), cancellationToken);

    /// <inheritdoc/>
    public virtual Task<Result> WriteFloatAsync(string address, float value, CancellationToken cancellationToken = default) =>
        WriteRegistersAsync(nameof(WriteFloatAsync), address, PlcValueConverter.FromFloat(value), cancellationToken);

    /// <inheritdoc/>
    public virtual Task<Result> WriteDoubleAsync(string address, double value, CancellationToken cancellationToken = default) =>
        WriteRegistersAsync(nameof(WriteDoubleAsync), address, PlcValueConverter.FromDouble(value), cancellationToken);

    /// <inheritdoc/>
    public virtual Task<Result> WriteStringAsync(string address, string value, CancellationToken cancellationToken = default) =>
        WriteRegistersAsync(
            nameof(WriteStringAsync),
            address,
            PlcValueConverter.FromString(value, Configuration.GetInt("StringLength", 256)),
            cancellationToken);

    /// <inheritdoc/>
    public virtual async Task<Result> WriteTagsAsync(
        IEnumerable<PlcTagWrite> writes, CancellationToken cancellationToken = default)
    {
        foreach (PlcTagWrite write in writes)
        {
            Result result = await WriteTagValueAsync(write, cancellationToken).ConfigureAwait(false);
            if (!result.IsSuccess)
            {
                return result;
            }
        }

        return Result.Ok();
    }

    /// <summary>构造当前状态快照。</summary>
    protected virtual DeviceStatus BuildStatus() => new()
    {
        Id = Id,
        Name = Name,
        Mode = Mode,
        State = State,
        ConnectionState = ConnectionState,
        IsHealthy = IsHealthy,
        Message = BuildStatusMessage(),
        Details = BuildStatusDetails()
    };

    /// <summary>构造默认状态描述，派生类可重写以补充信息。</summary>
    protected virtual string BuildStatusMessage() => $"协议：{Protocol}";

    /// <summary>构造默认状态明细，派生类可重写以补充实时数据。</summary>
    protected virtual IReadOnlyDictionary<string, string?> BuildStatusDetails() =>
        new Dictionary<string, string?>
        {
            ["Protocol"] = Protocol.ToString(),
            ["Category"] = Category.ToString(),
            ["Mode"] = Mode.ToString(),
            ["Description"] = Configuration.Description
        };

    /// <summary>触发状态变化事件。</summary>
    protected void RaiseStatusChanged()
    {
        StatusChanged?.Invoke(this, new DeviceStatusChangedEventArgs { DeviceId = Id, Status = BuildStatus() });
    }

    private async Task<Result<ushort[]>> ReadRegisterBlockAsync(
        string operation, string address, int count, CancellationToken cancellationToken)
    {
        try
        {
            Result<ushort[]> result = await ReadRegistersCoreAsync(address, count, cancellationToken).ConfigureAwait(false);
            if (!result.IsSuccess || result.Value is null)
            {
                return Result<ushort[]>.Fail(
                    result.IsSuccess ? "读取结果为空" : result.Message,
                    result.ErrorCode);
            }

            if (result.Value.Length < count)
            {
                return Result<ushort[]>.Fail($"读取到 {result.Value.Length} 个寄存器，期望 {count} 个", "InvalidLength");
            }

            return result;
        }
        catch (OperationCanceledException ex)
        {
            return Fail<ushort[]>(operation, ex);
        }
        catch (Exception ex)
        {
            return Fail<ushort[]>(operation, ex);
        }
    }

    private Task<Result> WriteRegistersAsync(
        string operation, string address, ushort[] values, CancellationToken cancellationToken) =>
        GuardAsync(operation, () => WriteRegistersCoreAsync(address, values, cancellationToken));

    private async Task<Result<object?>> ReadTagValueAsync(PlcTag tag, CancellationToken cancellationToken)
    {
        switch (tag.DataType)
        {
            case PlcDataType.Bit:
            {
                Result<bool> r = await ReadBitAsync(tag.Address, cancellationToken).ConfigureAwait(false);
                return r.IsSuccess ? Result<object?>.Ok(r.Value) : Result<object?>.Fail(r.Message, r.ErrorCode);
            }
            case PlcDataType.Int16:
            {
                Result<short> r = await ReadInt16Async(tag.Address, cancellationToken).ConfigureAwait(false);
                return r.IsSuccess ? Result<object?>.Ok(r.Value) : Result<object?>.Fail(r.Message, r.ErrorCode);
            }
            case PlcDataType.UInt16:
            {
                Result<ushort> r = await ReadUInt16Async(tag.Address, cancellationToken).ConfigureAwait(false);
                return r.IsSuccess ? Result<object?>.Ok(r.Value) : Result<object?>.Fail(r.Message, r.ErrorCode);
            }
            case PlcDataType.Int32:
            {
                Result<int> r = await ReadInt32Async(tag.Address, cancellationToken).ConfigureAwait(false);
                return r.IsSuccess ? Result<object?>.Ok(r.Value) : Result<object?>.Fail(r.Message, r.ErrorCode);
            }
            case PlcDataType.UInt32:
            {
                Result<uint> r = await ReadUInt32Async(tag.Address, cancellationToken).ConfigureAwait(false);
                return r.IsSuccess ? Result<object?>.Ok(r.Value) : Result<object?>.Fail(r.Message, r.ErrorCode);
            }
            case PlcDataType.Float:
            {
                Result<float> r = await ReadFloatAsync(tag.Address, cancellationToken).ConfigureAwait(false);
                return r.IsSuccess ? Result<object?>.Ok(r.Value) : Result<object?>.Fail(r.Message, r.ErrorCode);
            }
            case PlcDataType.Double:
            {
                Result<double> r = await ReadDoubleAsync(tag.Address, cancellationToken).ConfigureAwait(false);
                return r.IsSuccess ? Result<object?>.Ok(r.Value) : Result<object?>.Fail(r.Message, r.ErrorCode);
            }
            case PlcDataType.String:
            {
                Result<string> r = await ReadStringAsync(tag.Address, Math.Max(1, tag.Length), cancellationToken)
                    .ConfigureAwait(false);
                return r.IsSuccess ? Result<object?>.Ok(r.Value) : Result<object?>.Fail(r.Message, r.ErrorCode);
            }
            default:
                return Result<object?>.Fail($"不支持的数据类型：{tag.DataType}", "UnsupportedType");
        }
    }

    private async Task<Result> WriteTagValueAsync(PlcTagWrite write, CancellationToken cancellationToken)
    {
        PlcTag tag = write.Tag;
        switch (tag.DataType)
        {
            case PlcDataType.Bit:
                return PlcValueConverter.TryConvert(write.Value, typeof(bool), out object? bitValue)
                    ? await WriteBitAsync(tag.Address, (bool)bitValue!, cancellationToken).ConfigureAwait(false)
                    : Result.Fail($"标签 {tag.Name} 的值无法转换为布尔类型", "ConvertFailed");
            case PlcDataType.Int16:
                return await WriteConvertedAsync(tag, write.Value, typeof(short),
                    (v, ct) => WriteInt16Async(tag.Address, (short)v!, ct), cancellationToken).ConfigureAwait(false);
            case PlcDataType.UInt16:
                return await WriteConvertedAsync(tag, write.Value, typeof(ushort),
                    (v, ct) => WriteUInt16Async(tag.Address, (ushort)v!, ct), cancellationToken).ConfigureAwait(false);
            case PlcDataType.Int32:
                return await WriteConvertedAsync(tag, write.Value, typeof(int),
                    (v, ct) => WriteInt32Async(tag.Address, (int)v!, ct), cancellationToken).ConfigureAwait(false);
            case PlcDataType.UInt32:
                return await WriteConvertedAsync(tag, write.Value, typeof(uint),
                    (v, ct) => WriteUInt32Async(tag.Address, (uint)v!, ct), cancellationToken).ConfigureAwait(false);
            case PlcDataType.Float:
                return await WriteConvertedAsync(tag, write.Value, typeof(float),
                    (v, ct) => WriteFloatAsync(tag.Address, (float)v!, ct), cancellationToken).ConfigureAwait(false);
            case PlcDataType.Double:
                return await WriteConvertedAsync(tag, write.Value, typeof(double),
                    (v, ct) => WriteDoubleAsync(tag.Address, (double)v!, ct), cancellationToken).ConfigureAwait(false);
            case PlcDataType.String:
                return PlcValueConverter.TryConvert(write.Value, typeof(string), out object? text)
                    ? await WriteStringAsync(tag.Address, (string)text!, cancellationToken).ConfigureAwait(false)
                    : Result.Fail($"标签 {tag.Name} 的值无法转换为字符串", "ConvertFailed");
            default:
                return Result.Fail($"不支持的数据类型：{tag.DataType}", "UnsupportedType");
        }
    }

    private static async Task<Result> WriteConvertedAsync(
        PlcTag tag,
        object? source,
        Type targetType,
        Func<object?, CancellationToken, Task<Result>> write,
        CancellationToken cancellationToken)
    {
        if (!PlcValueConverter.TryConvert(source, targetType, out object? converted))
        {
            return Result.Fail($"标签 {tag.Name} 的值无法转换为 {targetType.Name}", "ConvertFailed");
        }

        return await write(converted, cancellationToken).ConfigureAwait(false);
    }
}
