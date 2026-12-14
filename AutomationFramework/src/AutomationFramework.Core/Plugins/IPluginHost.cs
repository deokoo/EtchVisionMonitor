using AutomationFramework.Core.Models;
using AutomationFramework.Core.Results;

namespace AutomationFramework.Core.Plugins;

/// <summary>插件发现、加载与生命周期管理契约</summary>
public interface IPluginHost
{
    IReadOnlyCollection<PluginDescriptor> Plugins { get; }

    Task<Result<IReadOnlyCollection<PluginDescriptor>>> DiscoverAsync(CancellationToken cancellationToken = default);
    Task<Result> LoadAsync(CancellationToken cancellationToken = default);
    Task<Result> StartAsync(CancellationToken cancellationToken = default);
    Task<Result> StopAsync(CancellationToken cancellationToken = default);

    event EventHandler<PluginDescriptor>? PluginStateChanged;
}
