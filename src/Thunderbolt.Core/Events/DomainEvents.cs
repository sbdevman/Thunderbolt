using Thunderbolt.Core.Identity;
using Thunderbolt.Core.Models;

namespace Thunderbolt.Core.Events;

/// <summary>
/// Marker interface for all Thunderbolt domain events.
/// </summary>
public interface IThunderboltEvent
{
    DateTimeOffset OccurredAt { get; }
    string TenantId { get; }
}

// ─── Load Test Lifecycle ───────────────────────────────────────

public sealed record LoadTestCreated(
    string TestId,
    string ScenarioId,
    string TenantId,
    string TestName,
    string Description,
    DateTimeOffset OccurredAt) : IThunderboltEvent;

public sealed record LoadTestInitializing(
    string TestId,
    string TenantId,
    int RequestedWorkerCount,
    DateTimeOffset OccurredAt) : IThunderboltEvent;

public sealed record LoadTestStarted(
    string TestId,
    string TenantId,
    int WorkerCount,
    int TargetVirtualUsers,
    DateTimeOffset OccurredAt) : IThunderboltEvent;

public sealed record LoadTestCompleted(
    string TestId,
    string TenantId,
    TimeSpan Duration,
    long TotalRequests,
    long TotalErrors,
    bool AssertionsPassed,
    DateTimeOffset OccurredAt,
    // ─── Final metrics snapshot (optional, defaults for backward compat) ───
    int WorkerCount = 0,
    int TargetVirtualUsers = 0,
    double AvgMs = 0,
    double MinMs = 0,
    double MaxMs = 0,
    double P50Ms = 0,
    double P75Ms = 0,
    double P90Ms = 0,
    double P95Ms = 0,
    double P99Ms = 0,
    double RequestsPerSecond = 0,
    long BytesSent = 0,
    long BytesReceived = 0) : IThunderboltEvent;

public sealed record LoadTestFailed(
    string TestId,
    string TenantId,
    string Reason,
    string? ExceptionDetails,
    DateTimeOffset OccurredAt) : IThunderboltEvent;

public sealed record LoadTestCancelled(
    string TestId,
    string TenantId,
    string CancelledBy,
    DateTimeOffset OccurredAt) : IThunderboltEvent;

public sealed record LoadTestStopping(
    string TestId,
    string TenantId,
    string Reason,
    DateTimeOffset OccurredAt) : IThunderboltEvent;

// ─── Scenario ──────────────────────────────────────────────────

public sealed record ScenarioRegistered(
    string ScenarioId,
    string TenantId,
    string Name,
    string Protocol,
    string DefinitionJson,
    DateTimeOffset OccurredAt) : IThunderboltEvent;

public sealed record ScenarioUpdated(
    string ScenarioId,
    string TenantId,
    string Name,
    string DefinitionJson,
    DateTimeOffset OccurredAt) : IThunderboltEvent;

public sealed record ScenarioDeleted(
    string ScenarioId,
    string TenantId,
    DateTimeOffset OccurredAt) : IThunderboltEvent;

// ─── Worker Lifecycle ──────────────────────────────────────────

public sealed record WorkerJoined(
    string WorkerId,
    string TenantId,
    string NodeAddress,
    string[] Roles,
    DateTimeOffset OccurredAt) : IThunderboltEvent;

public sealed record WorkerLeft(
    string WorkerId,
    string TenantId,
    string NodeAddress,
    string Reason,
    DateTimeOffset OccurredAt) : IThunderboltEvent;

public sealed record WorkerUnreachable(
    string WorkerId,
    string TenantId,
    string NodeAddress,
    DateTimeOffset OccurredAt) : IThunderboltEvent;

// ─── Virtual User Lifecycle ─────────────────────────────────────

public sealed record VirtualUserSpawned(
    string VirtualUserId,
    string TestId,
    string WorkerId,
    string TenantId,
    string ScenarioId,
    DateTimeOffset OccurredAt) : IThunderboltEvent;

public sealed record VirtualUserCompleted(
    string VirtualUserId,
    string TestId,
    string WorkerId,
    string TenantId,
    long TotalIterations,
    TimeSpan TotalDuration,
    DateTimeOffset OccurredAt) : IThunderboltEvent;

public sealed record VirtualUserFailed(
    string VirtualUserId,
    string TestId,
    string WorkerId,
    string TenantId,
    string Reason,
    DateTimeOffset OccurredAt) : IThunderboltEvent;

// ─── Metrics ───────────────────────────────────────────────────

public sealed record MetricRecorded(
    string TestId,
    string TenantId,
    MetricPoint Point,
    DateTimeOffset OccurredAt) : IThunderboltEvent;

public sealed record MetricsBatchFlushed(
    string TestId,
    string TenantId,
    int PointCount,
    DateTimeOffset WindowStart,
    DateTimeOffset WindowEnd,
    DateTimeOffset OccurredAt) : IThunderboltEvent;

// ─── Tenant ────────────────────────────────────────────────────

public sealed record TenantCreated(
    string TenantId,
    string Name,
    string AdminEmail,
    DateTimeOffset OccurredAt) : IThunderboltEvent;

public sealed record TenantUpdated(
    string TenantId,
    string Name,
    DateTimeOffset OccurredAt) : IThunderboltEvent;

public sealed record TenantSuspended(
    string TenantId,
    string Reason,
    DateTimeOffset OccurredAt) : IThunderboltEvent;
