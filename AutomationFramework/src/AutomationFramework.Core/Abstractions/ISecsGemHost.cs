using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;
using AutomationFramework.Core.Results;

namespace AutomationFramework.Core.Abstractions;

/// <summary>SECS/GEM 主机契约</summary>
public interface ISecsGemHost : IDevice
{
    SecsGemState CommunicationState { get; }

    Task<Result> SetControlStateAsync(bool online, CancellationToken cancellationToken = default);
    Task<Result> SendAsync(SecsMessage message, CancellationToken cancellationToken = default);
    Task<Result<SecsMessage?>> SendAndWaitReplyAsync(SecsMessage message, TimeSpan timeout, CancellationToken cancellationToken = default);
    Task<Result> ReplyAsync(SecsMessage primaryMessage, SecsMessage replyMessage, CancellationToken cancellationToken = default);
    Task<Result> ReportAlarmAsync(AlarmEvent alarm, CancellationToken cancellationToken = default);
    Task<Result> ClearAlarmAsync(string alarmId, CancellationToken cancellationToken = default);
    Task<Result> SendTerminalMessageAsync(string message, CancellationToken cancellationToken = default);

    event EventHandler<SecsMessage>? MessageReceived;
    event EventHandler<SecsGemState>? CommunicationStateChanged;
    event EventHandler<AlarmEvent>? AlarmReported;
    event EventHandler<string>? TerminalMessageReceived;
}
