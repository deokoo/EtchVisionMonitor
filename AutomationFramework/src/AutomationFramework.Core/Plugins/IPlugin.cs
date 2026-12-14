using AutomationFramework.Core.Models;

namespace AutomationFramework.Core.Plugins;

/// <summary>插件生命周期契约</summary>
public interface IPlugin
{
    PluginDescriptor Descriptor { get; }

    Task InitializeAsync(IPluginContext context, CancellationToken cancellationToken = default);
    Task StartAsync(CancellationToken cancellationToken = default);
    Task StopAsync(CancellationToken cancellationToken = default);
}
