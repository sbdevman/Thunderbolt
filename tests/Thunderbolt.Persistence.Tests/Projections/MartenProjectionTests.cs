using FluentAssertions;
using Thunderbolt.Core.Events;
using Thunderbolt.Core.Models;
using Thunderbolt.Persistence.Projections;

namespace Thunderbolt.Persistence.Tests.Projections;

public sealed class LoadTestSummaryProjectionTests
{
    private readonly LoadTestSummaryProjection _projection = new();
    private readonly DateTimeOffset _now = DateTimeOffset.UtcNow;

    [Fact]
    public void Create_LoadTestCreated_BuildsSummary()
    {
        var summary = _projection.Create(new LoadTestCreated("t1", "s1", "ten", "Test", "Desc", _now));

        summary.Id.Should().Be("t1");
        summary.TestName.Should().Be("Test");
        summary.ScenarioId.Should().Be("s1");
        summary.TenantId.Should().Be("ten");
        summary.Status.Should().Be(TestStatus.Created);
        summary.CreatedAt.Should().Be(_now);
    }

    [Fact]
    public void Apply_Initializing_SetsStatus()
    {
        var summary = _projection.Create(new LoadTestCreated("t1", "s1", "ten", "Test", "", _now));
        _projection.Apply(new LoadTestInitializing("t1", "ten", 3, _now), summary);
        summary.Status.Should().Be(TestStatus.Initializing);
    }

    [Fact]
    public void Apply_Started_SetsRunningAndWorkerInfo()
    {
        var summary = _projection.Create(new LoadTestCreated("t1", "s1", "ten", "Test", "", _now));
        _projection.Apply(new LoadTestStarted("t1", "ten", 3, 100, _now), summary);
        summary.Status.Should().Be(TestStatus.Running);
        summary.WorkerCount.Should().Be(3);
        summary.TargetVirtualUsers.Should().Be(100);
        summary.StartedAt.Should().Be(_now);
    }

    [Fact]
    public void Apply_Completed_SetsMetrics()
    {
        var summary = _projection.Create(new LoadTestCreated("t1", "s1", "ten", "Test", "", _now));
        _projection.Apply(new LoadTestCompleted("t1", "ten", TimeSpan.FromSeconds(60),
            1000, 5, true, _now,
            WorkerCount: 2, TargetVirtualUsers: 50,
            AvgMs: 10, P95Ms: 100, RequestsPerSecond: 50), summary);

        summary.Status.Should().Be(TestStatus.Completed);
        summary.TotalRequests.Should().Be(1000);
        summary.DurationSeconds.Should().Be(60);
        summary.AvgMs.Should().Be(10);
        summary.P95Ms.Should().Be(100);
        summary.WorkerCount.Should().Be(2);
    }

    [Fact]
    public void Apply_Completed_ZeroWorkerCount_DoesNotOverwrite()
    {
        var summary = _projection.Create(new LoadTestCreated("t1", "s1", "ten", "Test", "", _now));
        _projection.Apply(new LoadTestStarted("t1", "ten", 5, 200, _now), summary);
        _projection.Apply(new LoadTestCompleted("t1", "ten", TimeSpan.FromSeconds(30),
            500, 0, true, _now, WorkerCount: 0, TargetVirtualUsers: 0), summary);

        summary.WorkerCount.Should().Be(5);
        summary.TargetVirtualUsers.Should().Be(200);
    }

    [Fact]
    public void Apply_Failed_SetsFailureReason()
    {
        var summary = _projection.Create(new LoadTestCreated("t1", "s1", "ten", "Test", "", _now));
        _projection.Apply(new LoadTestFailed("t1", "ten", "Timeout", null, _now), summary);
        summary.Status.Should().Be(TestStatus.Failed);
        summary.FailureReason.Should().Be("Timeout");
    }

    [Fact]
    public void Apply_Cancelled_SetsStatus()
    {
        var summary = _projection.Create(new LoadTestCreated("t1", "s1", "ten", "Test", "", _now));
        _projection.Apply(new LoadTestCancelled("t1", "ten", "admin", _now), summary);
        summary.Status.Should().Be(TestStatus.Cancelled);
    }

    [Fact]
    public void Apply_Stopping_SetsStatus()
    {
        var summary = _projection.Create(new LoadTestCreated("t1", "s1", "ten", "Test", "", _now));
        _projection.Apply(new LoadTestStopping("t1", "ten", "manual", _now), summary);
        summary.Status.Should().Be(TestStatus.Stopping);
    }
}

public sealed class ScenarioProjectionTests
{
    private readonly ScenarioProjection _projection = new();
    private readonly DateTimeOffset _now = DateTimeOffset.UtcNow;

    [Fact]
    public void Create_ScenarioRegistered_BuildsReadModel()
    {
        var model = _projection.Create(new ScenarioRegistered("s1", "ten", "Test", "http", "{}", _now));
        model.Id.Should().Be("s1");
        model.Name.Should().Be("Test");
        model.Protocol.Should().Be("http");
        model.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public void Apply_Updated_ChangesNameAndJson()
    {
        var model = _projection.Create(new ScenarioRegistered("s1", "ten", "Old", "http", "{}", _now));
        _projection.Apply(new ScenarioUpdated("s1", "ten", "New", "{\"v\":2}", _now.AddMinutes(1)), model);
        model.Name.Should().Be("New");
        model.DefinitionJson.Should().Be("{\"v\":2}");
        model.UpdatedAt.Should().NotBeNull();
    }

    [Fact]
    public void Apply_Deleted_SetsIsDeleted()
    {
        var model = _projection.Create(new ScenarioRegistered("s1", "ten", "Test", "http", "{}", _now));
        _projection.Apply(new ScenarioDeleted("s1", "ten", _now), model);
        model.IsDeleted.Should().BeTrue();
    }
}

public sealed class TenantProjectionTests
{
    private readonly TenantProjection _projection = new();
    private readonly DateTimeOffset _now = DateTimeOffset.UtcNow;

    [Fact]
    public void Create_TenantCreated_BuildsReadModel()
    {
        var model = _projection.Create(new TenantCreated("t1", "Acme", "a@b.com", _now));
        model.Id.Should().Be("t1");
        model.Name.Should().Be("Acme");
        model.AdminEmail.Should().Be("a@b.com");
        model.IsSuspended.Should().BeFalse();
    }

    [Fact]
    public void Apply_Updated_ChangesName()
    {
        var model = _projection.Create(new TenantCreated("t1", "Old", "a@b.com", _now));
        _projection.Apply(new TenantUpdated("t1", "New", _now), model);
        model.Name.Should().Be("New");
    }

    [Fact]
    public void Apply_Suspended_SetsSuspended()
    {
        var model = _projection.Create(new TenantCreated("t1", "Acme", "a@b.com", _now));
        _projection.Apply(new TenantSuspended("t1", "Non-payment", _now), model);
        model.IsSuspended.Should().BeTrue();
    }
}

