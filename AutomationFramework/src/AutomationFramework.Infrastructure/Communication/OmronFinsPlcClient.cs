using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Services;

namespace AutomationFramework.Infrastructure.Communication;

/// <summary>
/// 欧姆龙 FINS 文本命令适配器。默认命令为 @RD/@WR，地址默认加 DM 前缀；
/// 具体帧格式可通过 Channel.Options 或 Parameters 中的命令模板覆盖，无需引用厂商 SDK。
/// </summary>
public sealed class OmronFinsPlcClient : TextProtocolPlcClientBase
{
    /// <summary>创建欧姆龙 FINS 客户端。</summary>
    public OmronFinsPlcClient(DeviceConfiguration configuration, IFrameworkLogger? logger = null)
        : base(configuration, logger)
    {
    }

    /// <inheritdoc/>
    public override CommunicationProtocol Protocol => CommunicationProtocol.OmronFins;

    /// <inheritdoc/>
    protected override string DefaultReadFormat => "@RD {0} {1}";

    /// <inheritdoc/>
    protected override string DefaultWriteFormat => "@WR {0} {1}";

    /// <inheritdoc/>
    protected override string DefaultAddressPrefix => "DM";
}
