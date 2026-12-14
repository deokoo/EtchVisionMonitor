using System.Globalization;
using System.IO.Ports;
using NModbus;
using NModbus.Interfaces;
using NModbus.IO;
using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Results;
using AutomationFramework.Core.Services;

namespace AutomationFramework.Infrastructure.Communication;

/// <summary>Modbus 寄存器区域。</summary>
internal enum ModbusArea
{
    /// <summary>线圈（可读写位）。</summary>
    Coil,
    /// <summary>离散输入（只读位）。</summary>
    DiscreteInput,
    /// <summary>保持寄存器（可读写字）。</summary>
    HoldingRegister,
    /// <summary>输入寄存器（只读字）。</summary>
    InputRegister
}

/// <summary>把 SerialPort 适配为 NModbus 所需的流资源。</summary>
internal sealed class SerialPortStreamResource : IStreamResource
{
    private readonly SerialPort _port;

    /// <summary>使用已打开的串口创建适配器。</summary>
    public SerialPortStreamResource(SerialPort port) => _port = port;

    /// <inheritdoc/>
    public int InfiniteTimeout => SerialPort.InfiniteTimeout;

    /// <inheritdoc/>
    public int ReadTimeout
    {
        get => _port.ReadTimeout;
        set => _port.ReadTimeout = value;
    }

    /// <inheritdoc/>
    public int WriteTimeout
    {
        get => _port.WriteTimeout;
        set => _port.WriteTimeout = value;
    }

    /// <inheritdoc/>
    public void DiscardInBuffer() => _port.DiscardInBuffer();

    /// <inheritdoc/>
    public int Read(byte[] buffer, int offset, int count) => _port.Read(buffer, offset, count);

    /// <inheritdoc/>
    public void Write(byte[] buffer, int offset, int count) => _port.Write(buffer, offset, count);

    /// <inheritdoc/>
    public void Dispose() => _port.Dispose();
}

/// <summary>Modbus RTU/TCP 客户端的公共实现：位映射线圈/离散输入，字映射 16 位寄存器。</summary>
public abstract class ModbusPlcClientBase : PlcClientBase
{
    private IModbusMaster? _master;

    /// <summary>创建 Modbus 客户端。</summary>
    protected ModbusPlcClientBase(DeviceConfiguration configuration, IFrameworkLogger? logger = null)
        : base(configuration, logger)
    {
        int unitId = Configuration.GetInt(
            "UnitId",
            Configuration.Channel is not null && Configuration.Channel.Options.TryGetValue("UnitId", out string? value) &&
            int.TryParse(value, out int parsed) ? parsed : 1);
        UnitId = (byte)Math.Clamp(unitId, 0, 247);
    }

    /// <summary>Modbus 从站地址。</summary>
    protected byte UnitId { get; }

    /// <summary>由派生类创建具体的 Modbus 主站。</summary>
    protected abstract Task<IModbusMaster> CreateMasterAsync(CancellationToken cancellationToken);

    /// <summary>由派生类释放底层串口或网络资源。</summary>
    protected abstract ValueTask ReleaseResourcesAsync();

    /// <inheritdoc/>
    protected override async Task<Result> ConnectCoreAsync(CancellationToken cancellationToken)
    {
        IModbusMaster master = await CreateMasterAsync(cancellationToken).ConfigureAwait(false);
        _master = master;
        return Result.Ok();
    }

    /// <inheritdoc/>
    protected override async Task<Result> DisconnectCoreAsync(CancellationToken cancellationToken)
    {
        if (_master is IDisposable disposable)
        {
            disposable.Dispose();
        }

        _master = null;
        await ReleaseResourcesAsync().ConfigureAwait(false);
        return Result.Ok();
    }

    /// <inheritdoc/>
    protected override async ValueTask DisposeCoreAsync() => await ReleaseResourcesAsync().ConfigureAwait(false);

    /// <inheritdoc/>
    protected override async Task<Result<bool>> ReadBitCoreAsync(string address, CancellationToken cancellationToken)
    {
        if (!TryGetMaster(out IModbusMaster? master, out Result<bool>? failure))
        {
            return failure!;
        }

        if (!TryParseAddress(address, bit: true, out ModbusArea area, out ushort start))
        {
            return Result<bool>.Fail($"无效的 Modbus 位地址：{address}", "InvalidAddress");
        }

        try
        {
            bool[] values = await Task.Run(
                () => area == ModbusArea.Coil
                    ? master!.ReadCoils(UnitId, start, 1)
                    : master!.ReadInputs(UnitId, start, 1),
                cancellationToken).ConfigureAwait(false);
            return values.Length > 0
                ? Result<bool>.Ok(values[0])
                : Result<bool>.Fail("Modbus 位读取返回空数组", "InvalidResponse");
        }
        catch (Exception ex)
        {
            return Fail<bool>(nameof(ReadBitCoreAsync), ex);
        }
    }

    /// <inheritdoc/>
    protected override async Task<Result<ushort[]>> ReadRegistersCoreAsync(
        string address, int count, CancellationToken cancellationToken)
    {
        if (!TryGetMaster(out IModbusMaster? master, out Result<ushort[]>? failure))
        {
            return failure!;
        }

        if (!TryParseAddress(address, bit: false, out ModbusArea area, out ushort start))
        {
            return Result<ushort[]>.Fail($"无效的 Modbus 寄存器地址：{address}", "InvalidAddress");
        }

        if (count <= 0 || count > 125)
        {
            return Result<ushort[]>.Fail($"寄存器读取数量必须在 1~125 之间，当前为 {count}", "InvalidCount");
        }

        try
        {
            ushort[] values = await Task.Run(
                () => area == ModbusArea.InputRegister
                    ? master!.ReadInputRegisters(UnitId, start, (ushort)count)
                    : master!.ReadHoldingRegisters(UnitId, start, (ushort)count),
                cancellationToken).ConfigureAwait(false);
            return Result<ushort[]>.Ok(values);
        }
        catch (Exception ex)
        {
            return Fail<ushort[]>(nameof(ReadRegistersCoreAsync), ex);
        }
    }

    /// <inheritdoc/>
    protected override async Task<Result> WriteBitCoreAsync(
        string address, bool value, CancellationToken cancellationToken)
    {
        if (!TryGetMaster(out IModbusMaster? master, out Result? failure))
        {
            return failure!;
        }

        if (!TryParseAddress(address, bit: true, out ModbusArea area, out ushort start))
        {
            return Fail(nameof(WriteBitCoreAsync), $"无效的 Modbus 位地址：{address}", "InvalidAddress");
        }

        if (area != ModbusArea.Coil)
        {
            return Fail(nameof(WriteBitCoreAsync), "离散输入为只读区域，无法写入", "ReadOnlyArea");
        }

        try
        {
            await Task.Run(() => master!.WriteSingleCoil(UnitId, start, value), cancellationToken)
                .ConfigureAwait(false);
            return Result.Ok();
        }
        catch (Exception ex)
        {
            string message = $"{GetType().Name}.{nameof(WriteBitCoreAsync)}失败：{ex.Message}";
            Log(AutomationFramework.Core.Enums.LogLevel.Error, message, ex);
            return Result.Fail(message, ex.GetType().Name);
        }
    }

    /// <inheritdoc/>
    protected override async Task<Result> WriteRegistersCoreAsync(
        string address, ushort[] values, CancellationToken cancellationToken)
    {
        if (!TryGetMaster(out IModbusMaster? master, out Result? failure))
        {
            return failure!;
        }

        if (!TryParseAddress(address, bit: false, out ModbusArea area, out ushort start))
        {
            return Fail(nameof(WriteRegistersCoreAsync), $"无效的 Modbus 寄存器地址：{address}", "InvalidAddress");
        }

        if (area != ModbusArea.HoldingRegister)
        {
            return Fail(nameof(WriteRegistersCoreAsync), "输入寄存器为只读区域，无法写入", "ReadOnlyArea");
        }

        try
        {
            ushort[] data = values;
            await Task.Run(() => master!.WriteMultipleRegisters(UnitId, start, data), cancellationToken)
                .ConfigureAwait(false);
            return Result.Ok();
        }
        catch (Exception ex)
        {
            string message = $"{GetType().Name}.{nameof(WriteRegistersCoreAsync)}失败：{ex.Message}";
            Log(AutomationFramework.Core.Enums.LogLevel.Error, message, ex);
            return Result.Fail(message, ex.GetType().Name);
        }
    }

    /// <summary>解析地址：支持 0xxxx/1xxxx/3xxxx/4xxxx 以及 C/DI/HR/H/IR/0x 前缀。</summary>
    internal static bool TryParseAddress(string address, bool bit, out ModbusArea area, out ushort start)
    {
        area = bit ? ModbusArea.Coil : ModbusArea.HoldingRegister;
        start = 0;
        if (string.IsNullOrWhiteSpace(address))
        {
            return false;
        }

        string text = address.Trim();
        if (text.StartsWith("0x", StringComparison.OrdinalIgnoreCase) &&
            ushort.TryParse(text.AsSpan(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out ushort hexValue))
        {
            start = hexValue;
            return true;
        }

        int index = 0;
        while (index < text.Length && char.IsLetter(text[index]))
        {
            index++;
        }

        string prefix = text[..index].ToUpperInvariant();
        if (!int.TryParse(text[index..], NumberStyles.Integer, CultureInfo.InvariantCulture, out int number) || number < 0)
        {
            return false;
        }

        switch (prefix)
        {
            case "C":
            case "COIL":
                area = ModbusArea.Coil;
                start = (ushort)(number > 0 ? number - 1 : number);
                return true;
            case "DI":
            case "D":
                area = ModbusArea.DiscreteInput;
                start = (ushort)(number > 0 ? number - 1 : number);
                return true;
            case "HR":
            case "H":
                area = ModbusArea.HoldingRegister;
                start = (ushort)(number > 0 ? number - 1 : number);
                return true;
            case "IR":
                area = ModbusArea.InputRegister;
                start = (ushort)(number > 0 ? number - 1 : number);
                return true;
            case "":
                if (number >= 10000)
                {
                    int group = number / 10000;
                    if (bit && group is 0 or 1)
                    {
                        area = group == 0 ? ModbusArea.Coil : ModbusArea.DiscreteInput;
                        start = (ushort)(number - (group * 10000 + 1));
                        return true;
                    }

                    if (!bit && group is 3 or 4)
                    {
                        area = group == 3 ? ModbusArea.InputRegister : ModbusArea.HoldingRegister;
                        start = (ushort)(number - (group * 10000 + 1));
                        return true;
                    }
                }

                start = (ushort)number;
                return true;
            default:
                return false;
        }
    }

    private bool TryGetMaster<T>(out IModbusMaster? master, out Result<T>? failure)
    {
        failure = null;
        master = _master;
        if (master is null)
        {
            failure = Result<T>.Fail("Modbus 主站未连接，请先调用 ConnectAsync", "NotConnected");
            return false;
        }

        return true;
    }

    private bool TryGetMaster(out IModbusMaster? master, out Result? failure)
    {
        failure = null;
        master = _master;
        if (master is null)
        {
            failure = Fail("读写操作", "Modbus 主站未连接，请先调用 ConnectAsync", "NotConnected");
            return false;
        }

        return true;
    }
}
