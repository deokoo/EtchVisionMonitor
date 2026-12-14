using AutomationFramework.Core.Enums;

namespace AutomationFramework.Core.Models;

/// <summary>SECS 消息通用表示</summary>
public sealed class SecsMessage
{
    public byte Stream { get; init; }
    public byte Function { get; init; }
    public bool ReplyExpected { get; init; }
    public ushort DeviceId { get; init; } = 1;
    public IReadOnlyDictionary<string, object?> Body { get; init; } = new Dictionary<string, object?>();
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.Now;
}

/// <summary>SECS 变量定义</summary>
public sealed class SecsVariable
{
    public string Name { get; init; } = string.Empty;
    public string Format { get; init; } = string.Empty;
    public object? Value { get; init; }
}

/// <summary>E84 信号集合</summary>
public sealed class E84SignalSet
{
    public bool LoadRequest { get; init; }
    public bool UnloadRequest { get; init; }
    public bool Ready { get; init; }
    public bool HoAvailable { get; init; }
    public bool EmergencyStop { get; init; }
    public bool TransferRequest { get; init; }
    public bool Busy { get; init; }
    public bool Complete { get; init; }
    public bool Continue { get; init; }
    public bool Valid { get; init; }
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.Now;
}

/// <summary>E84 搬运信息</summary>
public sealed class E84TransferInfo
{
    public int PortId { get; init; }
    public string CarrierId { get; init; } = string.Empty;
    public E84TransferState State { get; init; } = E84TransferState.Idle;
    public string? ErrorCode { get; init; }
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.Now;
}

/// <summary>E84 信号变化事件参数</summary>
public sealed class E84SignalChangedEventArgs : EventArgs
{
    public required string SignalName { get; init; }
    public bool Value { get; init; }
    public DateTimeOffset Timestamp { get; init; } = DateTimeOffset.Now;
}

/// <summary>E84 搬运状态变化事件参数</summary>
public sealed class E84TransferStateChangedEventArgs : EventArgs
{
    public required E84TransferInfo Transfer { get; init; }
    public E84TransferState? PreviousState { get; init; }
}
