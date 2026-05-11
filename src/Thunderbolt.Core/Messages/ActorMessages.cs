using Thunderbolt.Core.Models;

namespace Thunderbolt.Core.Messages;

/// <summary>
/// Marker interface for all actor messages, enabling serialization configuration.
/// </summary>
public interface IThunderboltMessage { }

// ─── Coordinator Commands ──────────────────────────────────────

public sealed record StartLoadTestCommand(
    string TestId,
    string ScenarioId,
    string TenantId,
    string TestName,
    string Description,
    string ScenarioDefinitionJson) : IThunderboltMessage;

public sealed record StopLoadTestCommand(
    string TestId,
    string TenantId,
    string StoppedBy) : IThunderboltMessage;

public sealed record CancelLoadTestCommand(
    string TestId,
    string TenantId,
    string CancelledBy) : IThunderboltMessage;

public sealed record GetTestStatusQuery(
    string TestId,
    string TenantId) : IThunderboltMessage;

// ─── Worker Commands ───────────────────────────────────────────

/// <summary>
/// Sent at worker startup to trigger sharded entity creation.
/// Cluster Sharding entities are lazy — they only spawn when a message arrives.
/// </summary>
public sealed record InitializeWorkerCommand(
    string WorkerId) : IThunderboltMessage;

public sealed record AssignWorkCommand(
    string TestId,
    string WorkerId,
    string TenantId,
    string ScenarioId,
    string ScenarioDefinitionJson,
    int VirtualUserCount) : IThunderboltMessage;

public sealed record StopWorkCommand(
    string TestId,
    string WorkerId,
    string TenantId) : IThunderboltMessage;

public sealed record WorkerHeartbeat(
    string WorkerId,
    string NodeAddress,
    int ActiveVirtualUsers,
    double CpuPercent,
    long MemoryMb,
    long MessagesPerSecond) : IThunderboltMessage;

// ─── Virtual User Commands ─────────────────────────────────────

public sealed record SpawnVirtualUserCommand(
    string VirtualUserId,
    string TestId,
    string WorkerId,
    string TenantId,
    string ScenarioId) : IThunderboltMessage;

public sealed record StopVirtualUserCommand(
    string VirtualUserId) : IThunderboltMessage;

// ─── Metrics Messages ──────────────────────────────────────────

public sealed record ReportMetricCommand(
    MetricPoint Point) : IThunderboltMessage;

public sealed record ReportMetricsBatchCommand(
    IReadOnlyList<MetricPoint> Points) : IThunderboltMessage;

public sealed record FlushMetricsCommand : IThunderboltMessage;

// ─── Responses ─────────────────────────────────────────────────

public sealed record TestStatusResponse(
    string TestId,
    TestStatus Status,
    int ActiveWorkers,
    int ActiveVirtualUsers,
    long TotalRequests,
    long TotalErrors,
    TimeSpan? Elapsed,
    MetricsBucket? LatestMetrics) : IThunderboltMessage;

public sealed record CommandAck(
    string CommandId,
    bool Success,
    string? ErrorMessage = null) : IThunderboltMessage
{
    public static CommandAck Ok(string commandId) => new(commandId, true);
    public static CommandAck Fail(string commandId, string error) => new(commandId, false, error);
}

// ─── Cluster Events ────────────────────────────────────────────

public sealed record WorkerRegistered(
    string WorkerId,
    string NodeAddress) : IThunderboltMessage;

public sealed record WorkerDeregistered(
    string WorkerId,
    string NodeAddress,
    string Reason) : IThunderboltMessage;

public sealed record TestProgressUpdate(
    string TestId,
    string TenantId,
    int ActiveVirtualUsers,
    long TotalRequests,
    long TotalErrors,
    double RequestsPerSecond,
    MetricsBucket? LatestBucket,
    TestStatus? Status = null) : IThunderboltMessage;

/// <summary>
/// Published to "metrics-raw" topic so InfluxDB sink can persist per-request data.
/// </summary>
public sealed record RawMetricPointsBatch(
    IReadOnlyList<MetricPoint> Points) : IThunderboltMessage;

