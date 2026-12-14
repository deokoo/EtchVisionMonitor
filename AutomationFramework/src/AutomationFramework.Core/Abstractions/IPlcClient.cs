using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;
using AutomationFramework.Core.Results;

namespace AutomationFramework.Core.Abstractions;

/// <summary>PLC 读写契约，可适配 Modbus/OPC UA/S7/MC/FINS/Panasonic 等</summary>
public interface IPlcClient : IDevice
{
    CommunicationProtocol Protocol { get; }

    Task<Result<bool>> ReadBitAsync(string address, CancellationToken cancellationToken = default);
    Task<Result<short>> ReadInt16Async(string address, CancellationToken cancellationToken = default);
    Task<Result<ushort>> ReadUInt16Async(string address, CancellationToken cancellationToken = default);
    Task<Result<int>> ReadInt32Async(string address, CancellationToken cancellationToken = default);
    Task<Result<uint>> ReadUInt32Async(string address, CancellationToken cancellationToken = default);
    Task<Result<float>> ReadFloatAsync(string address, CancellationToken cancellationToken = default);
    Task<Result<double>> ReadDoubleAsync(string address, CancellationToken cancellationToken = default);
    Task<Result<string>> ReadStringAsync(string address, int length, CancellationToken cancellationToken = default);
    Task<Result<IReadOnlyList<PlcTagValue>>> ReadTagsAsync(IEnumerable<PlcTag> tags, CancellationToken cancellationToken = default);

    Task<Result> WriteBitAsync(string address, bool value, CancellationToken cancellationToken = default);
    Task<Result> WriteInt16Async(string address, short value, CancellationToken cancellationToken = default);
    Task<Result> WriteUInt16Async(string address, ushort value, CancellationToken cancellationToken = default);
    Task<Result> WriteInt32Async(string address, int value, CancellationToken cancellationToken = default);
    Task<Result> WriteUInt32Async(string address, uint value, CancellationToken cancellationToken = default);
    Task<Result> WriteFloatAsync(string address, float value, CancellationToken cancellationToken = default);
    Task<Result> WriteDoubleAsync(string address, double value, CancellationToken cancellationToken = default);
    Task<Result> WriteStringAsync(string address, string value, CancellationToken cancellationToken = default);
    Task<Result> WriteTagsAsync(IEnumerable<PlcTagWrite> writes, CancellationToken cancellationToken = default);
}
