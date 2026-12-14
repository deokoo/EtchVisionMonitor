using System.Collections.Concurrent;
using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;
using AutomationFramework.Core.Results;
using AutomationFramework.Core.Services;

namespace AutomationFramework.Application.Services;

/// <summary>报警业务服务：去重、确认、清除并发布事件</summary>
public sealed class AlarmService
{
    private readonly IAlarmSink _sink;
    private readonly IEventBus _eventBus;
    private readonly ConcurrentDictionary<string, AlarmEvent> _active = new();

    public AlarmService(IAlarmSink sink, IEventBus eventBus)
    {
        _sink = sink;
        _eventBus = eventBus;
    }

    public Task<Result<IReadOnlyList<AlarmEvent>>> GetActiveAsync(CancellationToken cancellationToken = default) =>
        _sink.GetActiveAsync(cancellationToken);

    public async Task<Result> RaiseAsync(
        string code,
        string message,
        AlarmLevel level = AlarmLevel.Warning,
        string? deviceId = null,
        string? source = null,
        CancellationToken cancellationToken = default)
    {
        var key = $"{deviceId ?? "-"}:{code}";
        if (_active.ContainsKey(key))
        {
            return Result.Ok("报警已处于活动状态");
        }

        var alarm = new AlarmEvent
        {
            Id = $"ALM-{DateTimeOffset.Now:yyyyMMddHHmmssfff}-{code}",
            Code = code,
            Message = message,
            Level = level,
            DeviceId = deviceId,
            Source = source
        };

        var result = await _sink.RaiseAsync(alarm, cancellationToken);
        if (result.IsSuccess)
        {
            _active[key] = alarm;
            _eventBus.Publish(alarm);
        }

        return result;
    }

    public async Task<Result> AcknowledgeAsync(string alarmId, string user, CancellationToken cancellationToken = default)
    {
        var result = await _sink.AcknowledgeAsync(alarmId, user, cancellationToken);
        if (result.IsSuccess)
        {
            ReplaceActive(alarmId, alarm => new AlarmEvent
            {
                Id = alarm.Id,
                Code = alarm.Code,
                Message = alarm.Message,
                Level = alarm.Level,
                State = AlarmState.Acknowledged,
                Source = alarm.Source,
                DeviceId = alarm.DeviceId,
                RaisedAt = alarm.RaisedAt,
                AcknowledgedAt = DateTimeOffset.Now,
                AcknowledgedBy = user
            });
        }

        return result;
    }

    public async Task<Result> ClearAsync(string alarmId, string user, CancellationToken cancellationToken = default)
    {
        var result = await _sink.ClearAsync(alarmId, user, cancellationToken);
        if (result.IsSuccess)
        {
            foreach (var pair in _active.Where(pair => pair.Value.Id == alarmId))
            {
                _active.TryRemove(pair.Key, out _);
            }
        }

        return result;
    }

    private void ReplaceActive(string alarmId, Func<AlarmEvent, AlarmEvent> factory)
    {
        foreach (var pair in _active.Where(pair => pair.Value.Id == alarmId))
        {
            _active[pair.Key] = factory(pair.Value);
        }
    }
}
