using AutomationFramework.Application.Services;
using AutomationFramework.Core.Abstractions;
using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Plugins;
using AutomationFramework.Core.Services;
using AutomationFramework.Infrastructure.Data;
using AutomationFramework.Infrastructure.Devices;
using AutomationFramework.Infrastructure.Services;
using AutomationFramework.Presentation.ViewModels;
using Microsoft.Extensions.DependencyInjection;

namespace AutomationFramework.App;

/// <summary>
/// 应用服务注册（组合根）。由 <see cref="App"/> 与无界面视图测试共用，保证测试与运行时使用同一套装配。
/// </summary>
public static class ServiceRegistration
{
    public static IServiceCollection AddApplicationServices(this IServiceCollection services, AppConfiguration configuration)
    {
        services.AddSingleton(configuration);
        services.AddSingleton<IFrameworkLogger, FrameworkLogger>();
        services.AddSingleton<IEventBus, EventBus>();
        services.AddSingleton<IThemeService>(_ => new ThemeService(configuration));
        services.AddSingleton<ILocalizationService>(provider =>
            new LocalizationService(configuration, provider.GetRequiredService<IFrameworkLogger>()));
        services.AddSingleton<IDeviceModePolicy>(provider =>
            new DeviceModePolicy(configuration, provider.GetRequiredService<IFrameworkLogger>()));
        services.AddSingleton<IDeviceRegistry>(provider =>
            new DeviceRegistry(provider.GetRequiredService<IFrameworkLogger>()));
        services.AddSingleton<IDeviceFactory>(provider =>
            new DeviceFactory(provider.GetRequiredService<IDeviceModePolicy>(), provider.GetRequiredService<IFrameworkLogger>()));
        services.AddSingleton<DeviceManager>();

        services.AddSingleton<DatabaseInitializer>(provider =>
            new DatabaseInitializer(configuration.Database, provider.GetRequiredService<IFrameworkLogger>()));
        services.AddSingleton<IDataLogger>(provider =>
            new SqliteDataLogger(configuration.Database, provider.GetRequiredService<IFrameworkLogger>()));
        services.AddSingleton<IRecipeStore>(provider =>
            new SqliteRecipeStore(configuration.Database, provider.GetRequiredService<IFrameworkLogger>()));
        services.AddSingleton<IAlarmSink>(provider =>
            new SqliteAlarmSink(configuration.Database, provider.GetRequiredService<IFrameworkLogger>()));
        services.AddSingleton<IAuditLogger>(provider =>
            new SqliteAuditLogger(configuration.Database, provider.GetRequiredService<IFrameworkLogger>()));
        services.AddSingleton<IPmStore>(provider =>
            new SqlitePmStore(configuration.Database, provider.GetRequiredService<IFrameworkLogger>()));

        services.AddSingleton<ITimeSync>(provider => new SystemTimeSync(provider.GetRequiredService<IFrameworkLogger>()));
        services.AddSingleton<IUserSession>(provider =>
            new UserSession(provider.GetRequiredService<IFrameworkLogger>(), provider.GetRequiredService<IAuditLogger>()));
        services.AddSingleton<IPluginContext>(provider => new PluginContext(
            provider,
            provider.GetRequiredService<IFrameworkLogger>(),
            provider.GetRequiredService<IEventBus>(),
            provider.GetRequiredService<IDeviceRegistry>()));
        services.AddSingleton<IPluginHost>(provider => new PluginHost(
            configuration,
            provider.GetRequiredService<IPluginContext>(),
            provider.GetRequiredService<IFrameworkLogger>()));

        services.AddSingleton<EquipmentController>();
        services.AddSingleton<AlarmService>();
        services.AddSingleton<RecipeService>();
        services.AddSingleton<IScriptEngine, LuaScriptEngine>();
        services.AddSingleton<FlowEngine>();

        // 主窗口与页面视图模型：页面在每次导航时重建，离开时释放。
        services.AddTransient<MainViewModel>();
        services.AddTransient<DashboardViewModel>();
        services.AddTransient<DeviceMonitorViewModel>();
        services.AddTransient<CameraViewModel>();
        services.AddTransient<MotionViewModel>();
        services.AddTransient<IoViewModel>();
        services.AddTransient<ProcessViewModel>();
        services.AddTransient<RecipeViewModel>();
        services.AddTransient<AlarmViewModel>();
        services.AddTransient<TrendViewModel>();
        services.AddTransient<SecsGemViewModel>();
        services.AddTransient<E84ViewModel>();
        services.AddTransient<SettingsViewModel>();

        return services;
    }
}
