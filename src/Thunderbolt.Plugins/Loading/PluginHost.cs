using System.Reflection;
using System.Runtime.Loader;
using Microsoft.Extensions.Logging;
using Thunderbolt.Core.Protocols;

namespace Thunderbolt.Plugins.Loading;

/// <summary>
/// Discovers and loads protocol plugins from file system directories and NuGet packages.
/// Each plugin is loaded in its own AssemblyLoadContext for isolation.
/// </summary>
public sealed class PluginHost : IDisposable
{
    private readonly ILogger<PluginHost> _logger;
    private readonly List<PluginLoadContext> _loadContexts = new();
    private readonly Dictionary<string, IProtocolPlugin> _plugins = new();

    public IReadOnlyDictionary<string, IProtocolPlugin> Plugins => _plugins;

    public PluginHost(ILogger<PluginHost> logger)
    {
        _logger = logger;
    }

    /// <summary>
    /// Scan a directory for plugin DLLs and load them.
    /// </summary>
    public async Task LoadFromDirectoryAsync(string path, CancellationToken ct = default)
    {
        if (!Directory.Exists(path))
        {
            _logger.LogWarning("Plugin directory not found: {Path}", path);
            return;
        }

        var dlls = Directory.GetFiles(path, "*.dll", SearchOption.AllDirectories);
        foreach (var dll in dlls)
        {
            if (ct.IsCancellationRequested)
            {
                break;
            }

            try
            {
                await LoadPluginAsync(dll, ct);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to load plugin from {Dll}", dll);
            }
        }
    }

    /// <summary>
    /// Load a single plugin assembly.
    /// </summary>
    public async Task LoadPluginAsync(string assemblyPath, CancellationToken ct = default)
    {
        var loadContext = new PluginLoadContext(assemblyPath);
        _loadContexts.Add(loadContext);

        var assembly = loadContext.LoadFromAssemblyPath(Path.GetFullPath(assemblyPath));
        var pluginTypes = assembly.GetExportedTypes()
            .Where(t => typeof(IProtocolPlugin).IsAssignableFrom(t) && !t.IsAbstract && !t.IsInterface);

        foreach (var type in pluginTypes)
        {
            if (Activator.CreateInstance(type) is IProtocolPlugin plugin)
            {
                await plugin.InitializeAsync(ct);
                _plugins[plugin.ProtocolName] = plugin;
                _logger.LogInformation(
                    "Loaded protocol plugin: {Name} v{Version} ({Protocol})",
                    plugin.ProtocolName, plugin.Version, plugin.ProtocolType);
            }
        }
    }

    /// <summary>
    /// Get a plugin by protocol name.
    /// </summary>
    public IProtocolPlugin? GetPlugin(string protocolName) =>
        _plugins.GetValueOrDefault(protocolName);

    /// <summary>
    /// Create a protocol handler from a registered plugin.
    /// </summary>
    public IProtocolHandler? CreateHandler(string protocolName)
    {
        var plugin = GetPlugin(protocolName);
        return plugin?.CreateHandler();
    }

    public void Dispose()
    {
        foreach (var plugin in _plugins.Values)
        {
            plugin.ShutdownAsync(CancellationToken.None).GetAwaiter().GetResult();
        }
        _plugins.Clear();

        foreach (var ctx in _loadContexts)
        {
            ctx.Unload();
        }
        _loadContexts.Clear();
    }
}

/// <summary>
/// Isolated assembly load context for plugin assemblies.
/// Allows unloading of plugin assemblies when no longer needed.
/// </summary>
internal sealed class PluginLoadContext : AssemblyLoadContext
{
    private readonly AssemblyDependencyResolver _resolver;

    public PluginLoadContext(string pluginPath) : base(isCollectible: true)
    {
        _resolver = new AssemblyDependencyResolver(pluginPath);
    }

    protected override Assembly? Load(AssemblyName assemblyName)
    {
        var assemblyPath = _resolver.ResolveAssemblyToPath(assemblyName);
        return assemblyPath != null ? LoadFromAssemblyPath(assemblyPath) : null;
    }

    protected override IntPtr LoadUnmanagedDll(string unmanagedDllName)
    {
        var libraryPath = _resolver.ResolveUnmanagedDllToPath(unmanagedDllName);
        return libraryPath != null ? LoadUnmanagedDllFromPath(libraryPath) : IntPtr.Zero;
    }
}
