using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Services;

namespace AutomationFramework.Core.Plugins;

/// <summary>插件运行上下文</summary>
public interface IPluginContext
{
    IServiceProvider Services { get; }
    IFrameworkLogger Logger { get; }
    IEventBus EventBus { get; }
    IDeviceRegistry Devices { get; }
    IReadOnlyDictionary<string, string> Settings { get; }
}
