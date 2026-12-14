using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Plugins;
using AutomationFramework.Core.Services;

namespace AutomationFramework.Infrastructure.Services;

/// <summary>
/// 传递给插件的运行上下文，暴露宿主提供的服务与插件设置。
/// </summary>
public sealed class PluginContext : IPluginContext
{
    /// <summary>初始化插件上下文。</summary>
    /// <param name="services">宿主服务容器。</param>
    /// <param name="logger">框架日志。</param>
    /// <param name="eventBus">进程内事件总线。</param>
    /// <param name="devices">设备注册中心。</param>
    /// <param name="settings">插件可见的只读设置。</param>
    public PluginContext(
        IServiceProvider services,
        IFrameworkLogger logger,
        IEventBus eventBus,
        IDeviceRegistry devices,
        IReadOnlyDictionary<string, string>? settings = null)
    {
        Services = services ?? throw new ArgumentNullException(nameof(services));
        Logger = logger ?? throw new ArgumentNullException(nameof(logger));
        EventBus = eventBus ?? throw new ArgumentNullException(nameof(eventBus));
        Devices = devices ?? throw new ArgumentNullException(nameof(devices));
        Settings = settings is null
            ? new Dictionary<string, string>()
            : new Dictionary<string, string>(settings, StringComparer.Ordinal);
    }

    /// <summary>宿主服务容器。</summary>
    public IServiceProvider Services { get; }

    /// <summary>框架日志。</summary>
    public IFrameworkLogger Logger { get; }

    /// <summary>进程内事件总线。</summary>
    public IEventBus EventBus { get; }

    /// <summary>设备注册中心。</summary>
    public IDeviceRegistry Devices { get; }

    /// <summary>插件可见的只读设置。</summary>
    public IReadOnlyDictionary<string, string> Settings { get; }
}
