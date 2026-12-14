using System.Net.Sockets;
using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Services;
using NModbus;
using NModbus.Interfaces;

namespace AutomationFramework.Infrastructure.Communication;

/// <summary>基于 NModbus 的 Modbus TCP 客户端。</summary>
public sealed class ModbusTcpPlcClient : ModbusPlcClientBase
{
    private TcpClient? _client;

    /// <summary>创建 Modbus TCP 客户端。</summary>
    public ModbusTcpPlcClient(DeviceConfiguration configuration, IFrameworkLogger? logger = null)
        : base(configuration, logger)
    {
    }

    /// <inheritdoc/>
    public override CommunicationProtocol Protocol => CommunicationProtocol.ModbusTcp;

    /// <inheritdoc/>
    protected override async Task<IModbusMaster> CreateMasterAsync(CancellationToken cancellationToken)
    {
        string host = Configuration.GetParameter("Host", Configuration.Channel?.Host ?? string.Empty);
        int port = Configuration.GetInt(
            "Port", Configuration.Channel is { Port: > 0 } channel ? channel.Port : 502);
        if (string.IsNullOrWhiteSpace(host) || port <= 0)
        {
            throw new InvalidOperationException("Modbus TCP 配置缺少有效的 Host/Port");
        }

        TimeSpan timeout = Configuration.Channel?.Timeout ?? TimeSpan.FromSeconds(3);
        TcpClient client = new();
        client.ReceiveTimeout = (int)timeout.TotalMilliseconds;
        client.SendTimeout = (int)timeout.TotalMilliseconds;
        await client.ConnectAsync(host, port, cancellationToken).AsTask()
            .WaitAsync(timeout, cancellationToken).ConfigureAwait(false);
        _client = client;

        return new ModbusFactory().CreateMaster(client);
    }

    /// <inheritdoc/>
    protected override ValueTask ReleaseResourcesAsync()
    {
        _client?.Dispose();
        _client = null;
        return ValueTask.CompletedTask;
    }
}
