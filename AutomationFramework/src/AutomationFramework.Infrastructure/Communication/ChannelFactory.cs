using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;

namespace AutomationFramework.Infrastructure.Communication;

/// <summary>根据通信协议创建底层字节通道。</summary>
public sealed class ChannelFactory
{
    /// <summary>创建通道。Options 中设置 Simulated=true 时返回内存模拟通道。</summary>
    public IDeviceChannel Create(ChannelConfiguration configuration)
    {
        ChannelConfiguration channelConfiguration = configuration ?? new ChannelConfiguration();

        if (channelConfiguration.Options.TryGetValue("Simulated", out string? simulated) &&
            bool.TryParse(simulated, out bool isSimulated) && isSimulated)
        {
            return new SimulatedChannel(channelConfiguration);
        }

        return channelConfiguration.Protocol switch
        {
            CommunicationProtocol.Serial => new SerialPortChannel(channelConfiguration),
            CommunicationProtocol.ModbusRtu => new SerialPortChannel(channelConfiguration),
            CommunicationProtocol.Udp => new UdpChannel(channelConfiguration),
            _ => new TcpChannel(channelConfiguration)
        };
    }

    /// <summary>静态便捷方法，等价于创建一个工厂实例后调用 Create。</summary>
    public static IDeviceChannel CreateChannel(ChannelConfiguration configuration) =>
        new ChannelFactory().Create(configuration);
}
