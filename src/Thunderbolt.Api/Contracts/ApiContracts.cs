using Thunderbolt.Core.Models;

namespace Thunderbolt.Api.Contracts;

// ─── Load Tests ────────────────────────────────────────────────

public sealed record CreateLoadTestRequest(
    string ScenarioId,
    string TestName,
    string? Description);

public sealed record StopLoadTestRequest(
    string? StoppedBy);

public sealed record LoadTestResponse(
    string TestId,
    string ScenarioId,
    string TestName,
    string Description,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? CompletedAt,
    int WorkerCount,
    int TargetVirtualUsers,
    long TotalRequests,
    long TotalErrors,
    bool? AssertionsPassed,
    double? DurationSeconds,
    string? FailureReason,
    // ─── Final metrics snapshot ───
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
    long BytesReceived = 0);

public sealed record TestStatusLiveResponse(
    string TestId,
    string Status,
    int ActiveWorkers,
    int ActiveVirtualUsers,
    long TotalRequests,
    long TotalErrors,
    double? RequestsPerSecond,
    double? Elapsed,
    // ─── Latency percentiles (from coordinator's LatestMetrics) ───
    double AvgMs = 0,
    double MinMs = 0,
    double MaxMs = 0,
    double P50Ms = 0,
    double P75Ms = 0,
    double P90Ms = 0,
    double P95Ms = 0,
    double P99Ms = 0,
    double ErrorRate = 0);

// ─── Scenarios ─────────────────────────────────────────────────

public sealed record CreateScenarioRequest(
    string Name,
    string Protocol,
    string DefinitionJson);

public sealed record UpdateScenarioRequest(
    string Name,
    string DefinitionJson);

public sealed record ScenarioResponse(
    string ScenarioId,
    string Name,
    string Protocol,
    string DefinitionJson,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt);

// ─── Workers ───────────────────────────────────────────────────

public sealed record WorkerResponse(
    string WorkerId,
    string NodeAddress,
    string Status,
    int ActiveVirtualUsers,
    double CpuPercent,
    long MemoryMb);

// ─── Tenants ───────────────────────────────────────────────────

public sealed record CreateTenantRequest(
    string Name,
    string AdminEmail);

public sealed record TenantResponse(
    string TenantId,
    string Name,
    string AdminEmail,
    bool IsSuspended,
    DateTimeOffset CreatedAt);

// ─── Metrics ───────────────────────────────────────────────────

public sealed record MetricsQueryRequest(
    string TestId,
    DateTimeOffset? From,
    DateTimeOffset? To);

// ─── Common ────────────────────────────────────────────────────

public sealed record PagedResponse<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    long TotalCount);

public sealed record ApiError(
    string Code,
    string Message,
    string? TraceId = null);

// ─── SignalR Hub Messages ───────────────────────────────────────

public sealed record TestProgressHubMessage(
    string TestId,
    string TenantId,
    string Status,
    int ActiveWorkers,
    int ActiveVirtualUsers,
    long TotalRequests,
    long TotalErrors,
    double RequestsPerSecond,
    double? ElapsedSeconds,
    string? FailureReason,
    // ─── Latency percentiles (from MetricsBucket) ───
    double AvgMs = 0,
    double MinMs = 0,
    double MaxMs = 0,
    double P50Ms = 0,
    double P75Ms = 0,
    double P90Ms = 0,
    double P95Ms = 0,
    double P99Ms = 0,
    // ─── Derived summary fields ─────────────────────
    double ErrorRate = 0,
    long BytesSent = 0,
    long BytesReceived = 0);

public sealed record WorkerStatusHubMessage(
    string WorkerId,
    string NodeAddress,
    string Status,
    int ActiveVirtualUsers,
    double CpuPercent,
    long MemoryMb);

