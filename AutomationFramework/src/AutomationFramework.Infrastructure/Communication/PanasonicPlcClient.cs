using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Services;

namespace AutomationFramework.Infrastructure.Communication;

/// <summary>
/// 松下 PLC 文本命令适配器。默认命令为 ~RD/~WR，地址默认加 DT 前缀；
/// 协议细节通过 Channel.Options 或 Parameters 的配置项扩展，不依赖厂商 SDK。
/// </summary>
public sealed class PanasonicPlcClient : TextProtocolPlcClientBase
{
    /// <summary>创建松下 PLC 客户端。</summary>
    public PanasonicPlcClient(DeviceConfiguration configuration, IFrameworkLogger? logger = null)
        : base(configuration, logger)
    {
    }

    /// <inheritdoc/>
    public override CommunicationProtocol Protocol => CommunicationProtocol.Panasonic;

    /// <inheritdoc/>
    protected override string DefaultReadFormat => "~RD {0} {1}";

    /// <inheritdoc/>
    protected override string DefaultWriteFormat => "~WR {0} {1}";

    /// <inheritdoc/>
    protected override string DefaultAddressPrefix => "DT";
}
