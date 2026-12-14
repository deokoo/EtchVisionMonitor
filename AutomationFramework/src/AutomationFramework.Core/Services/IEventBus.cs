namespace AutomationFramework.Core.Services;

/// <summary>进程内松耦合事件总线</summary>
public interface IEventBus
{
    void Publish<TEvent>(TEvent eventMessage);
    IDisposable Subscribe<TEvent>(Action<TEvent> handler);
}
