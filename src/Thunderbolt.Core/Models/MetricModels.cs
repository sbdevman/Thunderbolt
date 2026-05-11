namespace Thunderbolt.Core.Models;

/// <summary>
/// A single recorded metric data point from a virtual user request.
/// </summary>
public sealed record MetricPoint
{
    public required DateTimeOffset Timestamp { get; init; }
    public required string TestId { get; init; }
    public required string ScenarioId { get; init; }
    public required string TenantId { get; init; }
    public required string WorkerId { get; init; }
    public required string Protocol { get; init; }
    public required string Endpoint { get; init; }
    public required string Method { get; init; }
    public required int StatusCode { get; init; }
    public required double DurationMs { get; init; }
    public double TtfbMs { get; init; }
    public double ConnectMs { get; init; }
    public double TlsMs { get; init; }
    public long BytesSent { get; init; }
    public long BytesReceived { get; init; }
    public bool IsError { get; init; }
    public string? ErrorMessage { get; init; }
}

/// <summary>
/// Aggregated metrics computed over a time window.
/// </summary>
public sealed record MetricsBucket
{
    public required DateTimeOffset WindowStart { get; init; }
    public required TimeSpan WindowSize { get; init; }
    public required string TestId { get; init; }
    public required string ScenarioId { get; init; }
    public required string TenantId { get; init; }
    public long TotalRequests { get; init; }
    public long ErrorCount { get; init; }
    public double MinMs { get; init; }
    public double MaxMs { get; init; }
    public double AvgMs { get; init; }
    public double P50Ms { get; init; }
    public double P75Ms { get; init; }
    public double P90Ms { get; init; }
    public double P95Ms { get; init; }
    public double P99Ms { get; init; }
    public double RequestsPerSecond { get; init; }
    public int ActiveVirtualUsers { get; init; }
    public long BytesSent { get; init; }
    public long BytesReceived { get; init; }
}

/// <summary>
/// Worker node health snapshot.
/// </summary>
public sealed record WorkerHealthSnapshot
{
    public required string WorkerId { get; init; }
    public required string NodeAddress { get; init; }
    public required DateTimeOffset Timestamp { get; init; }
    public double CpuPercent { get; init; }
    public long MemoryMb { get; init; }
    public int ActiveVirtualUsers { get; init; }
    public long MessagesPerSecond { get; init; }
    public WorkerStatus Status { get; init; }
}
