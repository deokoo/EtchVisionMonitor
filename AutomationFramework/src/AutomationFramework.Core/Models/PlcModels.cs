using AutomationFramework.Core.Enums;

namespace AutomationFramework.Core.Models;

/// <summary>PLC 标签定义</summary>
public sealed class PlcTag
{
    public string Name { get; init; } = string.Empty;
    public string Address { get; init; } = string.Empty;
    public PlcDataType DataType { get; init; } = PlcDataType.Bit;
    public int Length { get; init; } = 1;
    public string? Description { get; init; }
}

/// <summary>PLC 标签读取结果</summary>
public sealed class PlcTagValue
{
    public required PlcTag Tag { get; init; }
    public object? Value { get; init; }
    public bool QualityGood { get; init; } = true;
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.Now;
}

/// <summary>PLC 标签写入请求</summary>
public sealed class PlcTagWrite
{
    public required PlcTag Tag { get; init; }
    public object? Value { get; init; }
}
