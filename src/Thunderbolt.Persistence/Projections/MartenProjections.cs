// Marten SingleStreamProjection<T> requires instance methods for Create/Apply (convention-based discovery).
#pragma warning disable CA1822 // Mark members as static

using Marten.Events.Aggregation;
using Thunderbolt.Core.Events;
using Thunderbolt.Core.Models;

namespace Thunderbolt.Persistence.Projections;

/// <summary>
/// Marten single-stream projection that builds LoadTestSummary read model from LoadTest events.
/// </summary>
public sealed class LoadTestSummaryProjection : SingleStreamProjection<LoadTestSummary>
{
    public LoadTestSummary Create(LoadTestCreated e) => new()
    {
        Id = e.TestId,
        TestName = e.TestName,
        ScenarioId = e.ScenarioId,
        TenantId = e.TenantId,
        Description = e.Description,
        Status = TestStatus.Created,
        CreatedAt = e.OccurredAt
    };

    public void Apply(LoadTestInitializing e, LoadTestSummary summary)
    {
        summary.Status = TestStatus.Initializing;
    }

    public void Apply(LoadTestStarted e, LoadTestSummary summary)
    {
        summary.Status = TestStatus.Running;
        summary.WorkerCount = e.WorkerCount;
        summary.TargetVirtualUsers = e.TargetVirtualUsers;
        summary.StartedAt = e.OccurredAt;
    }

    public void Apply(LoadTestCompleted e, LoadTestSummary summary)
    {
        summary.Status = TestStatus.Completed;
        summary.TotalRequests = e.TotalRequests;
        summary.TotalErrors = e.TotalErrors;
        summary.AssertionsPassed = e.AssertionsPassed;
        summary.DurationSeconds = e.Duration.TotalSeconds;
        summary.CompletedAt = e.OccurredAt;
        // Persist final metrics snapshot
        if (e.WorkerCount > 0) summary.WorkerCount = e.WorkerCount;
        if (e.TargetVirtualUsers > 0) summary.TargetVirtualUsers = e.TargetVirtualUsers;
        summary.AvgMs = e.AvgMs;
        summary.MinMs = e.MinMs;
        summary.MaxMs = e.MaxMs;
        summary.P50Ms = e.P50Ms;
        summary.P75Ms = e.P75Ms;
        summary.P90Ms = e.P90Ms;
        summary.P95Ms = e.P95Ms;
        summary.P99Ms = e.P99Ms;
        summary.RequestsPerSecond = e.RequestsPerSecond;
        summary.BytesSent = e.BytesSent;
        summary.BytesReceived = e.BytesReceived;
    }

    public void Apply(LoadTestFailed e, LoadTestSummary summary)
    {
        summary.Status = TestStatus.Failed;
        summary.FailureReason = e.Reason;
        summary.CompletedAt = e.OccurredAt;
    }

    public void Apply(LoadTestCancelled e, LoadTestSummary summary)
    {
        summary.Status = TestStatus.Cancelled;
        summary.CompletedAt = e.OccurredAt;
    }

    public void Apply(LoadTestStopping e, LoadTestSummary summary)
    {
        summary.Status = TestStatus.Stopping;
    }
}

/// <summary>
/// Marten single-stream projection for Scenario read model.
/// </summary>
public sealed class ScenarioProjection : SingleStreamProjection<ScenarioReadModel>
{
    public ScenarioReadModel Create(ScenarioRegistered e) => new()
    {
        Id = e.ScenarioId,
        TenantId = e.TenantId,
        Name = e.Name,
        Protocol = e.Protocol,
        DefinitionJson = e.DefinitionJson,
        CreatedAt = e.OccurredAt
    };

    public void Apply(ScenarioUpdated e, ScenarioReadModel model)
    {
        model.Name = e.Name;
        model.DefinitionJson = e.DefinitionJson;
        model.UpdatedAt = e.OccurredAt;
    }

    public void Apply(ScenarioDeleted e, ScenarioReadModel model)
    {
        model.IsDeleted = true;
    }
}

/// <summary>
/// Marten single-stream projection for Tenant read model.
/// </summary>
public sealed class TenantProjection : SingleStreamProjection<TenantReadModel>
{
    public TenantReadModel Create(TenantCreated e) => new()
    {
        Id = e.TenantId,
        Name = e.Name,
        AdminEmail = e.AdminEmail,
        CreatedAt = e.OccurredAt
    };

    public void Apply(TenantUpdated e, TenantReadModel model)
    {
        model.Name = e.Name;
    }

    public void Apply(TenantSuspended e, TenantReadModel model)
    {
        model.IsSuspended = true;
    }
}
