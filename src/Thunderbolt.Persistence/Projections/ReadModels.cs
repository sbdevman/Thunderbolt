using Thunderbolt.Core.Models;

namespace Thunderbolt.Persistence.Projections;

/// <summary>
/// Read model projected from LoadTest events.
/// </summary>
public sealed class LoadTestSummary
{
    public string Id { get; set; } = string.Empty;
    public string TestName { get; set; } = string.Empty;
    public string ScenarioId { get; set; } = string.Empty;
    public string TenantId { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public TestStatus Status { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? StartedAt { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public int WorkerCount { get; set; }
    public int TargetVirtualUsers { get; set; }
    public long TotalRequests { get; set; }
    public long TotalErrors { get; set; }
    public bool? AssertionsPassed { get; set; }
    public double? DurationSeconds { get; set; }
    public string? FailureReason { get; set; }
    // ─── Final metrics snapshot (persisted from LoadTestCompleted) ───
    public double AvgMs { get; set; }
    public double MinMs { get; set; }
    public double MaxMs { get; set; }
    public double P50Ms { get; set; }
    public double P75Ms { get; set; }
    public double P90Ms { get; set; }
    public double P95Ms { get; set; }
    public double P99Ms { get; set; }
    public double RequestsPerSecond { get; set; }
    public long BytesSent { get; set; }
    public long BytesReceived { get; set; }
}

/// <summary>
/// Read model projected from Scenario events.
/// </summary>
public sealed class ScenarioReadModel
{
    public string Id { get; set; } = string.Empty;
    public string TenantId { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string Protocol { get; set; } = string.Empty;
    public string DefinitionJson { get; set; } = string.Empty;
    public bool IsDeleted { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }
}

/// <summary>
/// Read model projected from Tenant events.
/// </summary>
public sealed class TenantReadModel
{
    public string Id { get; set; } = string.Empty;
    public string Name { get; set; } = string.Empty;
    public string AdminEmail { get; set; } = string.Empty;
    public bool IsSuspended { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
}
