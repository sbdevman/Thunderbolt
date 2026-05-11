using Microsoft.Extensions.Logging;
using Thunderbolt.Core.Protocols;

namespace Thunderbolt.Plugins.Registry;

/// <summary>
/// Central registry for all protocol plugins (both built-in and dynamically loaded).
/// </summary>
public sealed class ProtocolRegistry
{
    private readonly Dictionary<string, IProtocolPlugin> _plugins = new(StringComparer.OrdinalIgnoreCase);
    private readonly ILogger<ProtocolRegistry> _logger;

    public ProtocolRegistry(ILogger<ProtocolRegistry> logger)
    {
        _logger = logger;
    }

    public void Register(IProtocolPlugin plugin)
    {
        _plugins[plugin.ProtocolName] = plugin;
        _logger.LogInformation("Registered protocol: {Name} ({Type})", plugin.ProtocolName, plugin.ProtocolType);
    }

    public IProtocolPlugin? Get(string protocolName) =>
        _plugins.GetValueOrDefault(protocolName);

    public IProtocolHandler? CreateHandler(string protocolName) =>
        Get(protocolName)?.CreateHandler();

    public IReadOnlyCollection<IProtocolPlugin> GetAll() => _plugins.Values;

    public bool HasProtocol(string protocolName) =>
        _plugins.ContainsKey(protocolName);
}
