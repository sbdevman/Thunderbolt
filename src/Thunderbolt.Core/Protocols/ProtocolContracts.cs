using Thunderbolt.Core.Models;

namespace Thunderbolt.Core.Protocols;

/// <summary>
/// Context provided to a protocol handler for executing a single request.
/// </summary>
public sealed class RequestContext
{
    public required string Endpoint { get; init; }
    public required string Method { get; init; }
    public Dictionary<string, string> Headers { get; init; } = new();
    public byte[]? Body { get; init; }
    public string? ContentType { get; init; }
    public TimeSpan Timeout { get; init; } = TimeSpan.FromSeconds(30);
    public Dictionary<string, object> Properties { get; init; } = new();
    public CancellationToken CancellationToken { get; init; }
}

/// <summary>
/// Result returned from a protocol handler after executing a request.
/// </summary>
public sealed class ResponseResult
{
    public required int StatusCode { get; init; }
    public required double DurationMs { get; init; }
    public double TtfbMs { get; init; }
    public double ConnectMs { get; init; }
    public double TlsMs { get; init; }
    public long BytesSent { get; init; }
    public long BytesReceived { get; init; }
    public bool IsError { get; init; }
    public string? ErrorMessage { get; init; }
    public Dictionary<string, string> ResponseHeaders { get; init; } = new();
    public byte[]? ResponseBody { get; init; }
}

/// <summary>
/// A protocol handler executes requests against a target system.
/// Each protocol (HTTP, gRPC, MQTT, etc.) implements this interface.
/// </summary>
public interface IProtocolHandler : IAsyncDisposable
{
    string ProtocolName { get; }
    Task InitializeAsync(ProtocolConfiguration configuration, CancellationToken ct = default);
    Task<ResponseResult> ExecuteAsync(RequestContext context, CancellationToken ct = default);
}

/// <summary>
/// Configuration for initializing a protocol handler.
/// </summary>
public sealed class ProtocolConfiguration
{
    public required ProtocolType ProtocolType { get; init; }
    public string? BaseUrl { get; init; }
    public int MaxConcurrentConnections { get; init; } = 100;
    public TimeSpan DefaultTimeout { get; init; } = TimeSpan.FromSeconds(30);
    public bool ValidateCertificates { get; init; } = true;
    public Dictionary<string, string> DefaultHeaders { get; init; } = new();
    public Dictionary<string, object> ExtendedProperties { get; init; } = new();
}

/// <summary>
/// A protocol plugin that provides one or more protocol handlers.
/// Implemented by built-in and custom protocol packages.
/// </summary>
public interface IProtocolPlugin
{
    string ProtocolName { get; }
    string Description { get; }
    string Version { get; }
    ProtocolType ProtocolType { get; }
    IProtocolHandler CreateHandler();
    IEnumerable<Type> GetStepTypes();
    Task InitializeAsync(CancellationToken ct = default);
    Task ShutdownAsync(CancellationToken ct = default);
}
