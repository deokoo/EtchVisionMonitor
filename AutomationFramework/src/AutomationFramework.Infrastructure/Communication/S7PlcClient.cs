using System.Globalization;
using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Results;
using AutomationFramework.Core.Services;
using S7.Net;

namespace AutomationFramework.Infrastructure.Communication;

/// <summary>基于 S7netplus 的西门子 S7 PLC 客户端，地址直接使用配置中的 tag address。</summary>
public sealed class S7PlcClient : PlcClientBase
{
    private Plc? _plc;

    /// <summary>创建 S7 客户端。</summary>
    public S7PlcClient(DeviceConfiguration configuration, IFrameworkLogger? logger = null)
        : base(configuration, logger)
    {
    }

    /// <inheritdoc/>
    public override CommunicationProtocol Protocol => CommunicationProtocol.S7;

    /// <inheritdoc/>
    protected override async Task<Result> ConnectCoreAsync(CancellationToken cancellationToken)
    {
        string host = Configuration.GetParameter("Host", Configuration.Channel?.Host ?? string.Empty);
        if (string.IsNullOrWhiteSpace(host))
        {
            return Fail(nameof(ConnectCoreAsync), "S7 配置缺少 PLC 地址（Host）", "MissingHost");
        }

        if (!Enum.TryParse(Configuration.GetParameter("CpuType", "S71500"), ignoreCase: true, out CpuType cpuType))
        {
            cpuType = CpuType.S71500;
        }

        short rack = (short)Configuration.GetInt("Rack", 0);
        short slot = (short)Configuration.GetInt("Slot", 1);
        _plc = new Plc(cpuType, host, rack, slot);
        await _plc.OpenAsync(cancellationToken).ConfigureAwait(false);
        return _plc.IsConnected
            ? Result.Ok()
            : Fail(nameof(ConnectCoreAsync), $"连接 S7 PLC {host} 失败，请检查 CPU 型号、IP 与机架/槽号", "ConnectFailed");
    }

    /// <inheritdoc/>
    protected override Task<Result> DisconnectCoreAsync(CancellationToken cancellationToken)
    {
        if (_plc is not null && _plc.IsConnected)
        {
            _plc.Close();
        }

        return Task.FromResult(Result.Ok());
    }

    /// <inheritdoc/>
    protected override ValueTask DisposeCoreAsync()
    {
        if (_plc is not null)
        {
            _plc.Close();
            _plc = null;
        }

        return ValueTask.CompletedTask;
    }

    /// <inheritdoc/>
    public override Task<Result<bool>> ReadBitAsync(string address, CancellationToken cancellationToken = default) =>
        ReadValueAsync(nameof(ReadBitAsync), address, v => Convert.ToBoolean(v, CultureInfo.InvariantCulture), cancellationToken);

    /// <inheritdoc/>
    public override Task<Result<short>> ReadInt16Async(string address, CancellationToken cancellationToken = default) =>
        ReadValueAsync(nameof(ReadInt16Async), address, v => Convert.ToInt16(v, CultureInfo.InvariantCulture), cancellationToken);

    /// <inheritdoc/>
    public override Task<Result<ushort>> ReadUInt16Async(string address, CancellationToken cancellationToken = default) =>
        ReadValueAsync(nameof(ReadUInt16Async), address, v => Convert.ToUInt16(v, CultureInfo.InvariantCulture), cancellationToken);

    /// <inheritdoc/>
    public override Task<Result<int>> ReadInt32Async(string address, CancellationToken cancellationToken = default) =>
        ReadValueAsync(nameof(ReadInt32Async), address, v => Convert.ToInt32(v, CultureInfo.InvariantCulture), cancellationToken);

    /// <inheritdoc/>
    public override Task<Result<uint>> ReadUInt32Async(string address, CancellationToken cancellationToken = default) =>
        ReadValueAsync(nameof(ReadUInt32Async), address, v => Convert.ToUInt32(v, CultureInfo.InvariantCulture), cancellationToken);

    /// <inheritdoc/>
    public override Task<Result<float>> ReadFloatAsync(string address, CancellationToken cancellationToken = default) =>
        ReadValueAsync(nameof(ReadFloatAsync), address, v => Convert.ToSingle(v, CultureInfo.InvariantCulture), cancellationToken);

    /// <inheritdoc/>
    public override Task<Result<double>> ReadDoubleAsync(string address, CancellationToken cancellationToken = default) =>
        ReadValueAsync(nameof(ReadDoubleAsync), address, v => Convert.ToDouble(v, CultureInfo.InvariantCulture), cancellationToken);

    /// <inheritdoc/>
    public override Task<Result<string>> ReadStringAsync(
        string address, int length, CancellationToken cancellationToken = default) =>
        ReadValueAsync(nameof(ReadStringAsync), address,
            v => Truncate(v is char[] chars ? new string(chars) : Convert.ToString(v, CultureInfo.InvariantCulture) ?? string.Empty, length),
            cancellationToken);

    /// <inheritdoc/>
    public override Task<Result> WriteBitAsync(string address, bool value, CancellationToken cancellationToken = default) =>
        WriteValueAsync(nameof(WriteBitAsync), address, value, cancellationToken);

    /// <inheritdoc/>
    public override Task<Result> WriteInt16Async(string address, short value, CancellationToken cancellationToken = default) =>
        WriteValueAsync(nameof(WriteInt16Async), address, value, cancellationToken);

    /// <inheritdoc/>
    public override Task<Result> WriteUInt16Async(string address, ushort value, CancellationToken cancellationToken = default) =>
        WriteValueAsync(nameof(WriteUInt16Async), address, value, cancellationToken);

    /// <inheritdoc/>
    public override Task<Result> WriteInt32Async(string address, int value, CancellationToken cancellationToken = default) =>
        WriteValueAsync(nameof(WriteInt32Async), address, value, cancellationToken);

    /// <inheritdoc/>
    public override Task<Result> WriteUInt32Async(string address, uint value, CancellationToken cancellationToken = default) =>
        WriteValueAsync(nameof(WriteUInt32Async), address, value, cancellationToken);

    /// <inheritdoc/>
    public override Task<Result> WriteFloatAsync(string address, float value, CancellationToken cancellationToken = default) =>
        WriteValueAsync(nameof(WriteFloatAsync), address, value, cancellationToken);

    /// <inheritdoc/>
    public override Task<Result> WriteDoubleAsync(string address, double value, CancellationToken cancellationToken = default) =>
        WriteValueAsync(nameof(WriteDoubleAsync), address, value, cancellationToken);

    /// <inheritdoc/>
    public override Task<Result> WriteStringAsync(string address, string value, CancellationToken cancellationToken = default) =>
        WriteValueAsync(nameof(WriteStringAsync), address, value ?? string.Empty, cancellationToken);

    private async Task<Result<T>> ReadValueAsync<T>(
        string operation, string address, Func<object?, T> convert, CancellationToken cancellationToken)
    {
        if (_plc is null || !_plc.IsConnected)
        {
            return Fail<T>(operation, "S7 PLC 尚未连接，请先调用 ConnectAsync", "NotConnected");
        }

        try
        {
            object? value = await _plc.ReadAsync(address, cancellationToken).ConfigureAwait(false);
            if (value is null)
            {
                return Fail<T>(operation, $"读取地址 {address} 返回空值", "InvalidResponse");
            }

            return Result<T>.Ok(convert(value));
        }
        catch (Exception ex)
        {
            return Fail<T>(operation, ex);
        }
    }

    private async Task<Result> WriteValueAsync(
        string operation, string address, object value, CancellationToken cancellationToken)
    {
        if (_plc is null || !_plc.IsConnected)
        {
            return Fail(operation, "S7 PLC 尚未连接，请先调用 ConnectAsync", "NotConnected");
        }

        try
        {
            await _plc.WriteAsync(address, value, cancellationToken).ConfigureAwait(false);
            return Result.Ok();
        }
        catch (Exception ex)
        {
            string message = $"{GetType().Name}.{operation}失败：{ex.Message}";
            Log(AutomationFramework.Core.Enums.LogLevel.Error, message, ex);
            return Result.Fail(message, ex.GetType().Name);
        }
    }

    private static string Truncate(string value, int length) =>
        value.Substring(0, Math.Min(Math.Max(0, length), value.Length));
}
