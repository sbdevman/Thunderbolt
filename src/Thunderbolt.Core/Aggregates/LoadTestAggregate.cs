using Thunderbolt.Core.Events;
using Thunderbolt.Core.Models;

namespace Thunderbolt.Core.Aggregates;

/// <summary>
/// Aggregate root for a load test lifecycle, reconstituted from events.
/// </summary>
public sealed class LoadTestAggregate
{
    public string Id { get; private set; } = string.Empty;
    public string ScenarioId { get; private set; } = string.Empty;
    public string TenantId { get; private set; } = string.Empty;
    public string TestName { get; private set; } = string.Empty;
    public string Description { get; private set; } = string.Empty;
    public TestStatus Status { get; private set; } = TestStatus.Created;
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? StartedAt { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }
    public int WorkerCount { get; private set; }
    public int TargetVirtualUsers { get; private set; }
    public long TotalRequests { get; private set; }
    public long TotalErrors { get; private set; }
    public bool? AssertionsPassed { get; private set; }
    public TimeSpan? Duration { get; private set; }
    public string? FailureReason { get; private set; }
    public string? CancelledBy { get; private set; }
    public int Version { get; private set; }

    public void Apply(LoadTestCreated e)
    {
        Id = e.TestId;
        ScenarioId = e.ScenarioId;
        TenantId = e.TenantId;
        TestName = e.TestName;
        Description = e.Description;
        Status = TestStatus.Created;
        CreatedAt = e.OccurredAt;
        Version++;
    }

    public void Apply(LoadTestInitializing e)
    {
        Status = TestStatus.Initializing;
        Version++;
    }

    public void Apply(LoadTestStarted e)
    {
        Status = TestStatus.Running;
        WorkerCount = e.WorkerCount;
        TargetVirtualUsers = e.TargetVirtualUsers;
        StartedAt = e.OccurredAt;
        Version++;
    }

    public void Apply(LoadTestCompleted e)
    {
        Status = TestStatus.Completed;
        TotalRequests = e.TotalRequests;
        TotalErrors = e.TotalErrors;
        AssertionsPassed = e.AssertionsPassed;
        Duration = e.Duration;
        CompletedAt = e.OccurredAt;
        if (e.WorkerCount > 0) WorkerCount = e.WorkerCount;
        if (e.TargetVirtualUsers > 0) TargetVirtualUsers = e.TargetVirtualUsers;
        Version++;
    }

    public void Apply(LoadTestFailed e)
    {
        Status = TestStatus.Failed;
        FailureReason = e.Reason;
        CompletedAt = e.OccurredAt;
        Version++;
    }

    public void Apply(LoadTestCancelled e)
    {
        Status = TestStatus.Cancelled;
        CancelledBy = e.CancelledBy;
        CompletedAt = e.OccurredAt;
        Version++;
    }

    public void Apply(LoadTestStopping e)
    {
        Status = TestStatus.Stopping;
        Version++;
    }
}
