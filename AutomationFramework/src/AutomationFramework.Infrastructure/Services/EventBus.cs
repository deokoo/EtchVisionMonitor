using AutomationFramework.Core.Services;

namespace AutomationFramework.Infrastructure.Services;

/// <summary>
/// 线程安全的进程内事件总线。订阅返回的句柄可用于取消订阅。
/// </summary>
public sealed class EventBus : IEventBus
{
    private readonly object _gate = new();
    private readonly Dictionary<Type, Dictionary<long, Delegate>> _handlers = new();
    private long _nextId;

    /// <summary>按事件类型发布消息；订阅者异常会被隔离，不影响其他订阅者。</summary>
    public void Publish<TEvent>(TEvent eventMessage)
    {
        ArgumentNullException.ThrowIfNull(eventMessage);

        Delegate[] snapshot;
        lock (_gate)
        {
            if (!_handlers.TryGetValue(typeof(TEvent), out var handlers) || handlers.Count == 0)
            {
                return;
            }

            snapshot = handlers.Values.ToArray();
        }

        foreach (var handler in snapshot)
        {
            try
            {
                ((Action<TEvent>)handler)(eventMessage);
            }
            catch (Exception)
            {
                // 事件总线不因单个订阅者的异常而中断发布流程。
            }
        }
    }

    /// <summary>订阅指定事件类型，返回可释放的订阅句柄。</summary>
    public IDisposable Subscribe<TEvent>(Action<TEvent> handler)
    {
        ArgumentNullException.ThrowIfNull(handler);

        long id;
        lock (_gate)
        {
            id = ++_nextId;
            if (!_handlers.TryGetValue(typeof(TEvent), out var handlers))
            {
                handlers = new Dictionary<long, Delegate>();
                _handlers[typeof(TEvent)] = handlers;
            }

            handlers[id] = handler;
        }

        return new Subscription(this, typeof(TEvent), id);
    }

    private void Unsubscribe(Type eventType, long id)
    {
        lock (_gate)
        {
            if (!_handlers.TryGetValue(eventType, out var handlers))
            {
                return;
            }

            handlers.Remove(id);
            if (handlers.Count == 0)
            {
                _handlers.Remove(eventType);
            }
        }
    }

    /// <summary>订阅句柄，重复释放不会造成副作用。</summary>
    private sealed class Subscription : IDisposable
    {
        private EventBus? _owner;
        private readonly Type _eventType;
        private readonly long _id;

        internal Subscription(EventBus owner, Type eventType, long id)
        {
            _owner = owner;
            _eventType = eventType;
            _id = id;
        }

        public void Dispose()
        {
            var owner = Interlocked.Exchange(ref _owner, null);
            owner?.Unsubscribe(_eventType, _id);
        }
    }
}
