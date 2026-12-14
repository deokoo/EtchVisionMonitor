using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Services;

namespace AutomationFramework.Infrastructure.Communication;

/// <summary>
/// 三菱 MC 协议文本适配器。默认命令为 RD/WR，地址默认加 D 前缀；
/// 可通过 Channel.Options 或 Parameters 覆盖 BitReadFormat、WordReadFormat、BitWriteFormat、WordWriteFormat、AddressPrefix。
/// </summary>
public sealed class MitsubishiMcPlcClient : TextProtocolPlcClientBase
{
    /// <summary>创建三菱 MC 客户端。</summary>
    public MitsubishiMcPlcClient(DeviceConfiguration configuration, IFrameworkLogger? logger = null)
        : base(configuration, logger)
    {
    }

    /// <inheritdoc/>
    public override CommunicationProtocol Protocol => CommunicationProtocol.MitsubishiMc;

    /// <inheritdoc/>
    protected override string DefaultReadFormat => "RD {0} {1}";

    /// <inheritdoc/>
    protected override string DefaultWriteFormat => "WR {0} {1}";

    /// <inheritdoc/>
    protected override string DefaultAddressPrefix => "D";
}
