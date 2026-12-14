using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;
using AutomationFramework.Core.Plugins;
using AutomationFramework.Core.Services;

namespace AutomationFramework.Plugins.Sample.Plugins;

/// <summary>示例插件：启动时注册一个演示设备</summary>
public sealed class SamplePlugin : IPlugin
{
    private IPluginContext? _context;
    private SampleDevice? _device;

    public PluginDescriptor Descriptor { get; } = new()
    {
        Id = "sample-plugin",
        Name = "示例插件",
        Version = "1.0.0",
        Description = "演示插件发现、加载、生命周期与设备注册",
        Author = "Automation Framework"
    };

    public Task InitializeAsync(IPluginContext context, CancellationToken cancellationToken = default)
    {
        _context = context;
        context.Logger.Log(LogLevel.Information, "示例插件已初始化", source: nameof(SamplePlugin));
        return Task.CompletedTask;
    }

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        if (_context is null)
        {
            return;
        }

        var configuration = new DeviceConfiguration
        {
            Id = "plugin.sample-device",
            Name = "示例插件设备",
            Category = DeviceCategory.Generic,
            Mode = DeviceMode.Simulation,
            Enabled = true,
            Description = "由示例插件动态注册"
        };

        _device = new SampleDevice(configuration, _context.Logger);
        var result = await _context.Devices.RegisterAsync(_device, cancellationToken);
        if (!result.IsSuccess)
        {
            _context.Logger.Log(LogLevel.Warning, $"示例设备注册失败：{result.Message}", source: nameof(SamplePlugin));
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken = default)
    {
        if (_context is null || _device is null)
        {
            return;
        }

        await _context.Devices.UnregisterAsync(_device.Id, cancellationToken);
        await _device.DisposeAsync();
        _device = null;
    }
}
