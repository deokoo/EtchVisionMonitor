using System.Reflection;
using AutomationFramework.Core.Configuration;
using AutomationFramework.Core.Enums;
using AutomationFramework.Core.Models;
using AutomationFramework.Core.Plugins;
using AutomationFramework.Core.Results;
using AutomationFramework.Core.Services;

namespace AutomationFramework.Infrastructure.Services;

/// <summary>
/// 根据应用配置通过 Assembly.LoadFrom + 反射发现插件，并管理其生命周期。
/// </summary>
public sealed class PluginHost : IPluginHost
{
    private readonly AppConfiguration _configuration;
    private readonly IPluginContext _context;
    private readonly IFrameworkLogger? _logger;
    private readonly object _gate = new();
    private readonly Dictionary<string, PluginDescriptor> _descriptors = new(StringComparer.Ordinal);
    private readonly Dictionary<string, IPlugin> _plugins = new(StringComparer.Ordinal);
    private readonly HashSet<string> _initialized = new(StringComparer.Ordinal);
    private readonly List<Assembly> _assemblies = new();
    private bool _discovered;

    /// <summary>初始化插件宿主。</summary>
    /// <param name="configuration">包含插件列表的应用配置。</param>
    /// <param name="context">插件运行上下文。</param>
    /// <param name="logger">可选框架日志。</param>
    public PluginHost(AppConfiguration configuration, IPluginContext context, IFrameworkLogger? logger = null)
    {
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        _context = context ?? throw new ArgumentNullException(nameof(context));
        _logger = logger;
    }

    /// <summary>插件状态变化事件。</summary>
    public event EventHandler<PluginDescriptor>? PluginStateChanged;

    /// <summary>当前已知插件描述的快照。</summary>
    public IReadOnlyCollection<PluginDescriptor> Plugins
    {
        get
        {
            lock (_gate)
            {
                return _descriptors.Values.ToList();
            }
        }
    }

    /// <summary>从配置的程序集路径发现 IPlugin 实现。</summary>
    public async Task<Result<IReadOnlyCollection<PluginDescriptor>>> DiscoverAsync(CancellationToken cancellationToken = default)
    {
        var errors = new List<string>();
        var discovered = new List<PluginDescriptor>();

        try
        {
            lock (_gate)
            {
                _descriptors.Clear();
                _plugins.Clear();
                _initialized.Clear();
                _assemblies.Clear();
                _discovered = false;
            }

            foreach (var item in _configuration.Plugins ?? new List<PluginConfiguration>())
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!item.Enabled)
                {
                    continue;
                }

                if (string.IsNullOrWhiteSpace(item.AssemblyPath))
                {
                    errors.Add($"{item.Id}: 未配置程序集路径");
                    continue;
                }

                try
                {
                    var relativePath = item.AssemblyPath!;
                    var fullPath = Path.GetFullPath(Path.IsPathRooted(relativePath)
                        ? relativePath
                        : Path.Combine(AppContext.BaseDirectory, relativePath));

                    if (!File.Exists(fullPath))
                    {
                        errors.Add($"{item.Id}: 程序集文件不存在（{fullPath}）");
                        continue;
                    }

                    var assembly = Assembly.LoadFrom(fullPath);
                    lock (_gate)
                    {
                        if (!_assemblies.Contains(assembly))
                        {
                            _assemblies.Add(assembly);
                        }
                    }

                    var types = FindPluginTypes(assembly, item.TypeName);
                    if (types.Count == 0)
                    {
                        errors.Add($"{item.Id}: 未找到 IPlugin 实现类型");
                        continue;
                    }

                    foreach (var type in types)
                    {
                        var plugin = Activator.CreateInstance(type) as IPlugin;
                        if (plugin is null)
                        {
                            errors.Add($"{type.FullName}: 无法创建插件实例");
                            continue;
                        }

                        var source = plugin.Descriptor ?? new PluginDescriptor();
                        var id = string.IsNullOrWhiteSpace(source.Id)
                            ? (string.IsNullOrWhiteSpace(item.Id) ? type.FullName ?? type.Name : item.Id)
                            : source.Id;
                        var descriptor = CreateDescriptor(source, id, PluginState.Discovered);

                        lock (_gate)
                        {
                            if (!_descriptors.TryAdd(id, descriptor))
                            {
                                errors.Add($"{id}: 插件编号重复");
                                continue;
                            }

                            _plugins[id] = plugin;
                        }

                        discovered.Add(descriptor);
                        PluginStateChanged?.Invoke(this, descriptor);
                    }
                }
                catch (Exception exception)
                {
                    errors.Add($"{item.Id}: {exception.Message}");
                    _logger?.Log(LogLevel.Warning, $"插件“{item.Id}”发现失败：{exception.Message}", exception, source: nameof(PluginHost));
                }
            }

            _discovered = true;
            return discovered.Count == 0 && errors.Count > 0
                ? Result<IReadOnlyCollection<PluginDescriptor>>.Fail(
                    $"未发现可用插件：{string.Join("；", errors)}", "PLUGIN_DISCOVER_FAILED")
                : Result<IReadOnlyCollection<PluginDescriptor>>.Ok(discovered);
        }
        catch (Exception exception)
        {
            return LogAndFail<IReadOnlyCollection<PluginDescriptor>>("插件发现失败", exception);
        }
    }

    /// <summary>初始化全部已发现插件。</summary>
    public async Task<Result> LoadAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            if (!await EnsureDiscoveredAsync(cancellationToken).ConfigureAwait(false))
            {
                return Result.Fail("插件发现失败，无法初始化。", "PLUGIN_DISCOVER_FAILED");
            }

            var errors = new List<string>();
            foreach (var pair in SnapshotPlugins())
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (IsInitialized(pair.Key))
                {
                    continue;
                }

                try
                {
                    await pair.Value.InitializeAsync(_context, cancellationToken).ConfigureAwait(false);
                    MarkInitialized(pair.Key);
                    UpdateState(pair.Key, PluginState.Initialized);
                    _logger?.Log(LogLevel.Information, $"插件已初始化：{pair.Key}", source: nameof(PluginHost));
                }
                catch (Exception exception)
                {
                    errors.Add($"{pair.Key}: {exception.Message}");
                    UpdateState(pair.Key, PluginState.Failed);
                    _logger?.Log(LogLevel.Error, $"插件初始化失败：{pair.Key}", exception, source: nameof(PluginHost));
                }
            }

            return errors.Count == 0
                ? Result.Ok()
                : Result.Fail($"插件初始化失败：{string.Join("；", errors)}", "PLUGIN_INIT_FAILED");
        }
        catch (Exception exception)
        {
            return LogAndFail("插件加载流程失败", exception);
        }
    }

    /// <summary>启动全部插件，尚未初始化的插件会先初始化。</summary>
    public async Task<Result> StartAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var loadResult = await LoadAsync(cancellationToken).ConfigureAwait(false);
            if (!loadResult.IsSuccess && !HasInitializedPlugins)
            {
                return Result.Fail(loadResult.Message, loadResult.ErrorCode);
            }

            var errors = new List<string>();
            foreach (var pair in SnapshotPlugins())
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!IsInitialized(pair.Key))
                {
                    continue;
                }

                try
                {
                    await pair.Value.StartAsync(cancellationToken).ConfigureAwait(false);
                    UpdateState(pair.Key, PluginState.Running);
                    _logger?.Log(LogLevel.Information, $"插件已启动：{pair.Key}", source: nameof(PluginHost));
                }
                catch (Exception exception)
                {
                    errors.Add($"{pair.Key}: {exception.Message}");
                    UpdateState(pair.Key, PluginState.Failed);
                    _logger?.Log(LogLevel.Error, $"插件启动失败：{pair.Key}", exception, source: nameof(PluginHost));
                }
            }

            return errors.Count == 0
                ? Result.Ok()
                : Result.Fail($"插件启动失败：{string.Join("；", errors)}", "PLUGIN_START_FAILED");
        }
        catch (Exception exception)
        {
            return LogAndFail("插件启动流程失败", exception);
        }
    }

    /// <summary>停止全部正在运行的插件。</summary>
    public async Task<Result> StopAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var errors = new List<string>();
            foreach (var pair in SnapshotPlugins())
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!IsInitialized(pair.Key))
                {
                    continue;
                }

                try
                {
                    await pair.Value.StopAsync(cancellationToken).ConfigureAwait(false);
                    UpdateState(pair.Key, PluginState.Stopped);
                    _logger?.Log(LogLevel.Information, $"插件已停止：{pair.Key}", source: nameof(PluginHost));
                }
                catch (Exception exception)
                {
                    errors.Add($"{pair.Key}: {exception.Message}");
                    UpdateState(pair.Key, PluginState.Failed);
                    _logger?.Log(LogLevel.Error, $"插件停止失败：{pair.Key}", exception, source: nameof(PluginHost));
                }
            }

            return errors.Count == 0
                ? Result.Ok()
                : Result.Fail($"插件停止失败：{string.Join("；", errors)}", "PLUGIN_STOP_FAILED");
        }
        catch (Exception exception)
        {
            return LogAndFail("插件停止流程失败", exception);
        }
    }

    private async Task<bool> EnsureDiscoveredAsync(CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            if (_discovered)
            {
                return true;
            }
        }

        var result = await DiscoverAsync(cancellationToken).ConfigureAwait(false);
        return result.IsSuccess;
    }

    private static IReadOnlyList<Type> FindPluginTypes(Assembly assembly, string? typeName)
    {
        if (!string.IsNullOrWhiteSpace(typeName))
        {
            var configured = assembly.GetType(typeName!, throwOnError: false);
            return configured is not null && typeof(IPlugin).IsAssignableFrom(configured) &&
                   !configured.IsAbstract && !configured.IsInterface
                ? new[] { configured }
                : Array.Empty<Type>();
        }

        return assembly.GetTypes()
            .Where(type => typeof(IPlugin).IsAssignableFrom(type) && !type.IsAbstract && !type.IsInterface)
            .ToList();
    }

    private static PluginDescriptor CreateDescriptor(PluginDescriptor source, string id, PluginState state) => new()
    {
        Id = id,
        Name = string.IsNullOrWhiteSpace(source.Name) ? id : source.Name,
        Version = string.IsNullOrWhiteSpace(source.Version) ? "1.0.0" : source.Version,
        Description = source.Description,
        Author = source.Author,
        Dependencies = source.Dependencies ?? Array.Empty<string>(),
        State = state
    };

    private KeyValuePair<string, IPlugin>[] SnapshotPlugins()
    {
        lock (_gate)
        {
            return _plugins.ToArray();
        }
    }

    private bool IsInitialized(string id)
    {
        lock (_gate)
        {
            return _initialized.Contains(id);
        }
    }

    private bool HasInitializedPlugins
    {
        get
        {
            lock (_gate)
            {
                return _initialized.Count > 0;
            }
        }
    }

    private void MarkInitialized(string id)
    {
        lock (_gate)
        {
            _initialized.Add(id);
        }
    }

    private void UpdateState(string id, PluginState state)
    {
        PluginDescriptor? updated = null;
        lock (_gate)
        {
            if (_descriptors.TryGetValue(id, out var current))
            {
                updated = CreateDescriptor(current, current.Id, state);
                _descriptors[id] = updated;
            }
        }

        if (updated is not null)
        {
            PluginStateChanged?.Invoke(this, updated);
        }
    }

    private Result LogAndFail(string message, Exception exception)
    {
        _logger?.Log(LogLevel.Error, $"{message}：{exception.Message}", exception, source: nameof(PluginHost));
        return Result.Fail($"{message}：{exception.Message}", "PLUGIN_HOST_ERROR");
    }

    private Result<T> LogAndFail<T>(string message, Exception exception)
    {
        _logger?.Log(LogLevel.Error, $"{message}：{exception.Message}", exception, source: nameof(PluginHost));
        return Result<T>.Fail($"{message}：{exception.Message}", "PLUGIN_HOST_ERROR");
    }
}
