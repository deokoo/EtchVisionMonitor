using System.Globalization;
using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Results;
using AutomationFramework.Core.Services;
using Opc.Ua;
using Opc.Ua.Client;

namespace AutomationFramework.Infrastructure.Communication;

/// <summary>
/// OPC UA 客户端：节点地址直接作为 NodeId 字符串使用，读取通过 ReadValueAsync，写入通过封装的 WriteValueAsync。
/// 为保持最小可用且不依赖外部证书文件，默认使用匿名身份和未加密端点；用户名/密码可通过 Parameters 配置。
/// </summary>
public sealed class OpcUaPlcClient : PlcClientBase
{
    private Session? _session;

    /// <summary>创建 OPC UA 客户端。</summary>
    public OpcUaPlcClient(DeviceConfiguration configuration, IFrameworkLogger? logger = null)
        : base(configuration, logger)
    {
    }

    /// <inheritdoc/>
    public override CommunicationProtocol Protocol => CommunicationProtocol.OpcUa;

    /// <inheritdoc/>
    protected override async Task<Result> ConnectCoreAsync(CancellationToken cancellationToken)
    {
        int timeoutMs = (int)(Configuration.Channel?.Timeout ?? TimeSpan.FromSeconds(5)).TotalMilliseconds;
        string url = Configuration.GetParameter("ServerUrl", Configuration.Channel?.Host ?? string.Empty);
        if (string.IsNullOrWhiteSpace(url))
        {
            return Fail(nameof(ConnectCoreAsync), "OPC UA 配置缺少服务端地址（ServerUrl/Host）", "MissingEndpoint");
        }

        if (!url.Contains("://", StringComparison.Ordinal))
        {
            int port = Configuration.GetInt(
                "Port", Configuration.Channel is { Port: > 0 } channel ? channel.Port : 4840);
            url = $"opc.tcp://{url}:{port}";
        }

        ApplicationConfiguration application = CreateApplicationConfiguration(timeoutMs);
        await application.Validate(ApplicationType.Client).ConfigureAwait(false);
        EndpointDescription description = CoreClientUtils.SelectEndpoint(application, url, false, timeoutMs);
        var endpoint = new ConfiguredEndpoint(null, description, EndpointConfiguration.Create(application));

        string? user = Configuration.GetParameter("UserName");
        string password = Configuration.GetParameter("Password");
        IUserIdentity identity = string.IsNullOrWhiteSpace(user)
            ? new UserIdentity()
            : new UserIdentity(user, password);

        _session = await Session.Create(
            application,
            endpoint,
            false,
            false,
            Name,
            (uint)Math.Max(1000, timeoutMs),
            identity,
            null,
            cancellationToken).ConfigureAwait(false);
        return _session is null
            ? Fail(nameof(ConnectCoreAsync), "创建 OPC UA 会话失败", "SessionNull")
            : Result.Ok();
    }

    /// <inheritdoc/>
    protected override async Task<Result> DisconnectCoreAsync(CancellationToken cancellationToken)
    {
        await CloseSessionAsync().ConfigureAwait(false);
        return Result.Ok();
    }

    /// <inheritdoc/>
    protected override async ValueTask DisposeCoreAsync() => await CloseSessionAsync().ConfigureAwait(false);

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
            v => (Convert.ToString(v, CultureInfo.InvariantCulture) ?? string.Empty).Substring(
                0, Math.Min(Math.Max(0, length), (Convert.ToString(v, CultureInfo.InvariantCulture) ?? string.Empty).Length)),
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

    private ApplicationConfiguration CreateApplicationConfiguration(int timeoutMs) => new()
    {
        ApplicationName = Name,
        ApplicationUri = $"urn:{Environment.MachineName}:AutomationFramework:{Id}",
        ProductUri = "urn:AutomationFramework",
        ApplicationType = ApplicationType.Client,
        SecurityConfiguration = new SecurityConfiguration
        {
            ApplicationCertificate = new CertificateIdentifier
            {
                StoreType = "Directory",
                StorePath = "%LocalApplicationData%/OPC Foundation/CertificateStores/MachineDefault",
                SubjectName = $"CN={Name}"
            },
            TrustedPeerCertificates = new CertificateTrustList
            {
                StoreType = "Directory",
                StorePath = "%LocalApplicationData%/OPC Foundation/CertificateStores/UA Applications"
            },
            TrustedIssuerCertificates = new CertificateTrustList
            {
                StoreType = "Directory",
                StorePath = "%LocalApplicationData%/OPC Foundation/CertificateStores/UA Certificate Authorities"
            },
            RejectedCertificateStore = new CertificateStoreIdentifier
            {
                StoreType = "Directory",
                StorePath = "%LocalApplicationData%/OPC Foundation/CertificateStores/RejectedCertificates"
            },
            AutoAcceptUntrustedCertificates = true
        },
        TransportQuotas = new TransportQuotas { OperationTimeout = timeoutMs },
        ClientConfiguration = new ClientConfiguration { DefaultSessionTimeout = timeoutMs },
        TraceConfiguration = new TraceConfiguration()
    };

    private async Task<Result<T>> ReadValueAsync<T>(
        string operation, string address, Func<object?, T> convert, CancellationToken cancellationToken)
    {
        if (_session is null)
        {
            return Fail<T>(operation, "OPC UA 会话尚未建立，请先调用 ConnectAsync", "NotConnected");
        }

        try
        {
            NodeId nodeId = NodeId.Parse(address);
            DataValue dataValue = await _session.ReadValueAsync(nodeId, cancellationToken).ConfigureAwait(false);
            if (StatusCode.IsBad(dataValue.StatusCode))
            {
                return Fail<T>(operation, $"读取节点 {address} 失败：{dataValue.StatusCode}", "BadStatusCode");
            }

            object? raw = dataValue.Value is Variant variant ? variant.Value : dataValue.Value;
            return Result<T>.Ok(convert(raw));
        }
        catch (Exception ex)
        {
            return Fail<T>(operation, ex);
        }
    }

    /// <summary>写入节点值：当前 OPC UA 包未提供 ReadValueAsync 对应的简单写入扩展，这里封装标准 WriteAsync 服务调用。</summary>
    private async Task<Result> WriteValueAsync(
        string operation, string address, object value, CancellationToken cancellationToken)
    {
        if (_session is null)
        {
            return Fail(operation, "OPC UA 会话尚未建立，请先调用 ConnectAsync", "NotConnected");
        }

        try
        {
            var writeValue = new WriteValue
            {
                NodeId = NodeId.Parse(address),
                AttributeId = Attributes.Value,
                Value = new DataValue(new Variant(value))
            };
            var values = new WriteValueCollection { writeValue };
            int timeoutMs = (int)(Configuration.Channel?.Timeout ?? TimeSpan.FromSeconds(5)).TotalMilliseconds;
            var header = new RequestHeader { TimeoutHint = (uint)Math.Max(1000, timeoutMs) };

            await _session.WriteAsync(header, values, cancellationToken).ConfigureAwait(false);
            return Result.Ok();
        }
        catch (Exception ex)
        {
            string message = $"{GetType().Name}.{operation}失败：{ex.Message}";
            Log(AutomationFramework.Core.Enums.LogLevel.Error, message, ex);
            return Result.Fail(message, ex.GetType().Name);
        }
    }

    private async ValueTask CloseSessionAsync()
    {
        Session? session = _session;
        _session = null;
        if (session is null)
        {
            return;
        }

        try
        {
            await session.CloseAsync().ConfigureAwait(false);
        }
        catch (Exception)
        {
            // 断开时忽略会话关闭异常，避免影响设备状态切换。
        }
        finally
        {
            if (session is IDisposable disposable)
            {
                disposable.Dispose();
            }
        }
    }
}
