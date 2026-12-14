using AutomationFramework.Core.Enums;

namespace AutomationFramework.Core.Models;

/// <summary>插件描述信息</summary>
public sealed class PluginDescriptor
{
    public string Id { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Version { get; init; } = "1.0.0";
    public string? Description { get; init; }
    public string? Author { get; init; }
    public IReadOnlyList<string> Dependencies { get; init; } = Array.Empty<string>();
    public PluginState State { get; init; } = PluginState.Discovered;
}
