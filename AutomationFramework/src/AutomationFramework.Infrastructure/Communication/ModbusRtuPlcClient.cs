using System.IO.Ports;
using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Services;
using NModbus;
using NModbus.Interfaces;
using NModbus.IO;

namespace AutomationFramework.Infrastructure.Communication;

/// <summary>基于 NModbus 的 Modbus RTU 客户端。</summary>
public sealed class ModbusRtuPlcClient : ModbusPlcClientBase
{
    private SerialPort? _port;

    /// <summary>创建 Modbus RTU 客户端。</summary>
    public ModbusRtuPlcClient(DeviceConfiguration configuration, IFrameworkLogger? logger = null)
        : base(configuration, logger)
    {
    }

    /// <inheritdoc/>
    public override CommunicationProtocol Protocol => CommunicationProtocol.ModbusRtu;

    /// <inheritdoc/>
    protected override Task<IModbusMaster> CreateMasterAsync(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        string portName = Configuration.GetParameter("PortName", Configuration.Channel?.PortName ?? string.Empty);
        if (string.IsNullOrWhiteSpace(portName))
        {
            throw new InvalidOperationException("Modbus RTU 配置缺少串口名称（PortName）");
        }

        if (!Enum.TryParse(Configuration.GetParameter("Parity", Configuration.Channel?.Parity ?? "None"),
                ignoreCase: true, out Parity parity))
        {
            parity = Parity.None;
        }

        if (!Enum.TryParse(Configuration.GetParameter("StopBits", Configuration.Channel?.StopBits ?? "One"),
                ignoreCase: true, out StopBits stopBits))
        {
            stopBits = StopBits.One;
        }

        int baudRate = Configuration.GetInt("BaudRate", Configuration.Channel?.BaudRate ?? 9600);
        int dataBits = Configuration.GetInt("DataBits", Configuration.Channel?.DataBits ?? 8);
        int timeout = (int)(Configuration.Channel?.Timeout ?? TimeSpan.FromSeconds(3)).TotalMilliseconds;

        SerialPort port = new(portName, baudRate, parity, dataBits, stopBits)
        {
            ReadTimeout = timeout,
            WriteTimeout = timeout
        };
        port.Open();
        _port = port;

        var factory = new ModbusFactory();
        IStreamResource stream = new SerialPortStreamResource(port);
        var transport = factory.CreateRtuTransport(stream);
        IModbusMaster master = factory.CreateMaster(transport);
        return Task.FromResult(master);
    }

    /// <inheritdoc/>
    protected override ValueTask ReleaseResourcesAsync()
    {
        _port?.Dispose();
        _port = null;
        return ValueTask.CompletedTask;
    }
}
