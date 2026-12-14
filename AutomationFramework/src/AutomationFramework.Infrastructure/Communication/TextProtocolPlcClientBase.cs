using System.Globalization;
using System.Text;
using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Results;
using AutomationFramework.Core.Services;

namespace AutomationFramework.Infrastructure.Communication;

/// <summary>
/// 基于 IDeviceChannel 的 ASCII/文本命令 PLC 适配器公共实现。
/// 命令模板、地址前缀、响应长度等均可通过 Channel.Options 或 DeviceConfiguration.Parameters 覆盖。
/// 默认约定：读取响应为大写十六进制字符（每个 16 位寄存器 4 个字符），写入响应包含 OK/ACK 表示成功。
/// </summary>
public abstract class TextProtocolPlcClientBase : PlcClientBase
{
    private IDeviceChannel? _channel;

    /// <summary>创建文本协议适配器。</summary>
    protected TextProtocolPlcClientBase(DeviceConfiguration configuration, IFrameworkLogger? logger = null)
        : base(configuration, logger)
    {
    }

    /// <summary>品牌默认的读取命令模板，{0} 为地址、{1} 为数量。</summary>
    protected abstract string DefaultReadFormat { get; }

    /// <summary>品牌默认的写入命令模板，{0} 为地址、{1} 为值。</summary>
    protected abstract string DefaultWriteFormat { get; }

    /// <summary>品牌默认地址前缀。</summary>
    protected abstract string DefaultAddressPrefix { get; }

    /// <inheritdoc/>
    protected override async Task<Result> ConnectCoreAsync(CancellationToken cancellationToken)
    {
        ChannelConfiguration? channelConfiguration = Configuration.Channel;
        if (channelConfiguration is null)
        {
            string host = Configuration.GetParameter("Host");
            int port = Configuration.GetInt("Port");
            if (string.IsNullOrWhiteSpace(host) || port <= 0)
            {
                return Fail(nameof(ConnectCoreAsync), "缺少通道配置或 Host/Port 参数", "MissingChannel");
            }

            channelConfiguration = new ChannelConfiguration
            {
                Protocol = Protocol,
                Host = host,
                Port = port,
                Timeout = TimeSpan.FromMilliseconds(Math.Max(100, Configuration.GetInt("TimeoutMs", 3000)))
            };
        }

        _channel = new ChannelFactory().Create(channelConfiguration);
        Result openResult = await _channel.OpenAsync(cancellationToken).ConfigureAwait(false);
        return openResult.IsSuccess
            ? Result.Ok()
            : Fail(nameof(ConnectCoreAsync), openResult.Message, openResult.ErrorCode);
    }

    /// <inheritdoc/>
    protected override async Task<Result> DisconnectCoreAsync(CancellationToken cancellationToken)
    {
        if (_channel is null)
        {
            return Result.Ok();
        }

        Result result = await _channel.CloseAsync(cancellationToken).ConfigureAwait(false);
        await _channel.DisposeAsync().ConfigureAwait(false);
        _channel = null;
        return result;
    }

    /// <inheritdoc/>
    protected override async ValueTask DisposeCoreAsync()
    {
        if (_channel is not null)
        {
            await _channel.DisposeAsync().ConfigureAwait(false);
            _channel = null;
        }
    }

    /// <inheritdoc/>
    protected override async Task<Result<bool>> ReadBitCoreAsync(string address, CancellationToken cancellationToken)
    {
        if (_channel is null)
        {
            return Result<bool>.Fail("通道尚未连接，请先调用 ConnectAsync", "NotConnected");
        }

        try
        {
            string command = FormatCommand(
                GetOption("BitReadFormat", DefaultReadFormat),
                address,
                1,
                useAddressPrefix: true);
            int headerChars = GetOptionInt("ResponseHeaderChars", 0);
            int expected = headerChars + GetOptionInt("BitResponseChars", 1);
            string response = await QueryAsync(command, expected, cancellationToken).ConfigureAwait(false);
            if (response.Length <= headerChars)
            {
                return Result<bool>.Fail("位读取响应为空", "InvalidResponse");
            }

            char first = response[headerChars];
            return Result<bool>.Ok(first != '0' && first != '\0');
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
        if (_channel is null)
        {
            return Result<ushort[]>.Fail("通道尚未连接，请先调用 ConnectAsync", "NotConnected");
        }

        if (count <= 0)
        {
            return Result<ushort[]>.Fail($"寄存器数量必须大于 0，当前为 {count}", "InvalidCount");
        }

        try
        {
            string command = FormatCommand(
                GetOption("WordReadFormat", DefaultReadFormat),
                address,
                count,
                useAddressPrefix: true);
            int headerChars = GetOptionInt("ResponseHeaderChars", 0);
            int expected = headerChars + (count * 4);
            string response = await QueryAsync(command, expected, cancellationToken).ConfigureAwait(false);
            if (response.Length < expected)
            {
                return Result<ushort[]>.Fail($"响应长度不足：期望 {expected} 字符，实际 {response.Length} 字符", "InvalidResponse");
            }

            var registers = new ushort[count];
            for (int i = 0; i < count; i++)
            {
                string hex = response.Substring(headerChars + i * 4, 4);
                if (!ushort.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out registers[i]))
                {
                    return Result<ushort[]>.Fail($"响应包含非法十六进制数据：{hex}", "InvalidResponse");
                }
            }

            return Result<ushort[]>.Ok(registers);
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
        if (_channel is null)
        {
            return Fail(nameof(WriteBitCoreAsync), "通道尚未连接，请先调用 ConnectAsync", "NotConnected");
        }

        try
        {
            string command = FormatCommand(
                GetOption("BitWriteFormat", DefaultWriteFormat),
                address,
                value ? 1 : 0,
                useAddressPrefix: true);
            return await WriteAndCheckAsync(command, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            string message = $"{GetType().Name}.{nameof(WriteBitCoreAsync)}失败：{ex.Message}";
            Log(LogLevel.Error, message, ex);
            return Result.Fail(message, ex.GetType().Name);
        }
    }

    /// <inheritdoc/>
    protected override async Task<Result> WriteRegistersCoreAsync(
        string address, ushort[] values, CancellationToken cancellationToken)
    {
        if (_channel is null)
        {
            return Fail(nameof(WriteRegistersCoreAsync), "通道尚未连接，请先调用 ConnectAsync", "NotConnected");
        }

        try
        {
            string separator = GetOption("ValueSeparator", string.Empty);
            string data = string.Join(separator, values.Select(v => v.ToString("X4", CultureInfo.InvariantCulture)));
            string command = FormatCommand(
                GetOption("WordWriteFormat", DefaultWriteFormat),
                address,
                data,
                useAddressPrefix: true);
            return await WriteAndCheckAsync(command, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex)
        {
            string message = $"{GetType().Name}.{nameof(WriteRegistersCoreAsync)}失败：{ex.Message}";
            Log(LogLevel.Error, message, ex);
            return Result.Fail(message, ex.GetType().Name);
        }
    }

    private async Task<string> QueryAsync(string command, int expectedChars, CancellationToken cancellationToken)
    {
        string terminator = DecodeTerminator(GetOption("CommandTerminator", "\r"));
        byte[] request = Encoding.ASCII.GetBytes(command + terminator);
        Result<byte[]> response = await _channel!.QueryAsync(request, Math.Max(1, expectedChars), cancellationToken)
            .ConfigureAwait(false);
        if (!response.IsSuccess || response.Value is null)
        {
            throw new InvalidOperationException(response.IsSuccess ? "响应为空" : response.Message);
        }

        return Encoding.ASCII.GetString(response.Value);
    }

    private async Task<Result> WriteAndCheckAsync(string command, CancellationToken cancellationToken)
    {
        string response = await QueryAsync(command, GetOptionInt("WriteResponseChars", 2), cancellationToken)
            .ConfigureAwait(false);
        if (response.Contains("NG", StringComparison.OrdinalIgnoreCase) ||
            response.Contains("ERR", StringComparison.OrdinalIgnoreCase))
        {
            return Fail("写入操作", $"设备返回错误响应：{response.Trim()}", "DeviceError");
        }

        return Result.Ok();
    }

    private string FormatCommand(string format, string address, object argument, bool useAddressPrefix)
    {
        string prefix = GetOption("AddressPrefix", DefaultAddressPrefix);
        string target = useAddressPrefix && !string.IsNullOrEmpty(prefix) ? prefix + address : address;
        try
        {
            return string.Format(CultureInfo.InvariantCulture, format, target, argument);
        }
        catch (FormatException)
        {
            throw new InvalidOperationException($"无效的命令模板：{format}");
        }
    }

    private string GetOption(string key, string fallback)
    {
        if (Configuration.Channel?.Options.TryGetValue(key, out string? channelValue) == true &&
            !string.IsNullOrWhiteSpace(channelValue))
        {
            return channelValue;
        }

        return Configuration.GetParameter(key, fallback);
    }

    private int GetOptionInt(string key, int fallback) =>
        int.TryParse(GetOption(key, fallback.ToString(CultureInfo.InvariantCulture)), out int value) ? value : fallback;

    private static string DecodeTerminator(string terminator) => terminator switch
    {
        "\\r\\n" => "\r\n",
        "\\r" => "\r",
        "\\n" => "\n",
        _ => terminator
    };
}
