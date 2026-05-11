using FluentAssertions;
using Thunderbolt.Core.Aggregates;
using Thunderbolt.Core.Events;
using Thunderbolt.Core.Models;

namespace Thunderbolt.Core.Tests.Aggregates;

public sealed class LoadTestAggregateTests
{
    private readonly LoadTestAggregate _sut = new();
    private readonly DateTimeOffset _now = DateTimeOffset.UtcNow;

    [Fact]
    public void Apply_LoadTestCreated_SetsAllProperties()
    {
        var e = new LoadTestCreated("t1", "s1", "ten1", "Test", "Desc", _now);
        _sut.Apply(e);

        _sut.Id.Should().Be("t1");
        _sut.ScenarioId.Should().Be("s1");
        _sut.TenantId.Should().Be("ten1");
        _sut.TestName.Should().Be("Test");
        _sut.Description.Should().Be("Desc");
        _sut.Status.Should().Be(TestStatus.Created);
        _sut.CreatedAt.Should().Be(_now);
        _sut.Version.Should().Be(1);
    }

    [Fact]
    public void Apply_LoadTestInitializing_SetsStatusAndIncrementsVersion()
    {
        _sut.Apply(new LoadTestCreated("t1", "s1", "ten1", "Test", "", _now));
        _sut.Apply(new LoadTestInitializing("t1", "ten1", 3, _now));

        _sut.Status.Should().Be(TestStatus.Initializing);
        _sut.Version.Should().Be(2);
    }

    [Fact]
    public void Apply_LoadTestStarted_SetsRunningStatusAndWorkerInfo()
    {
        _sut.Apply(new LoadTestCreated("t1", "s1", "ten1", "Test", "", _now));
        var started = new LoadTestStarted("t1", "ten1", 3, 100, _now);
        _sut.Apply(started);

        _sut.Status.Should().Be(TestStatus.Running);
        _sut.WorkerCount.Should().Be(3);
        _sut.TargetVirtualUsers.Should().Be(100);
        _sut.StartedAt.Should().Be(_now);
    }

    [Fact]
    public void Apply_LoadTestCompleted_SetsAllMetrics()
    {
        _sut.Apply(new LoadTestCreated("t1", "s1", "ten1", "Test", "", _now));
        var completed = new LoadTestCompleted("t1", "ten1", TimeSpan.FromSeconds(60),
            1000, 5, true, _now, WorkerCount: 2, TargetVirtualUsers: 50);
        _sut.Apply(completed);

        _sut.Status.Should().Be(TestStatus.Completed);
        _sut.TotalRequests.Should().Be(1000);
        _sut.TotalErrors.Should().Be(5);
        _sut.AssertionsPassed.Should().BeTrue();
        _sut.Duration.Should().Be(TimeSpan.FromSeconds(60));
        _sut.CompletedAt.Should().Be(_now);
        _sut.WorkerCount.Should().Be(2);
        _sut.TargetVirtualUsers.Should().Be(50);
    }

    [Fact]
    public void Apply_LoadTestCompleted_ZeroWorkerCount_DoesNotOverwrite()
    {
        _sut.Apply(new LoadTestCreated("t1", "s1", "ten1", "Test", "", _now));
        _sut.Apply(new LoadTestStarted("t1", "ten1", 5, 200, _now));
        _sut.Apply(new LoadTestCompleted("t1", "ten1", TimeSpan.FromSeconds(30),
            500, 0, true, _now, WorkerCount: 0, TargetVirtualUsers: 0));

        _sut.WorkerCount.Should().Be(5);
        _sut.TargetVirtualUsers.Should().Be(200);
    }

    [Fact]
    public void Apply_LoadTestFailed_SetsFailureReason()
    {
        _sut.Apply(new LoadTestCreated("t1", "s1", "ten1", "Test", "", _now));
        _sut.Apply(new LoadTestFailed("t1", "ten1", "Timeout", "details", _now));

        _sut.Status.Should().Be(TestStatus.Failed);
        _sut.FailureReason.Should().Be("Timeout");
        _sut.CompletedAt.Should().Be(_now);
    }

    [Fact]
    public void Apply_LoadTestCancelled_SetsCancelledBy()
    {
        _sut.Apply(new LoadTestCreated("t1", "s1", "ten1", "Test", "", _now));
        _sut.Apply(new LoadTestCancelled("t1", "ten1", "admin", _now));

        _sut.Status.Should().Be(TestStatus.Cancelled);
        _sut.CancelledBy.Should().Be("admin");
        _sut.CompletedAt.Should().Be(_now);
    }

    [Fact]
    public void Apply_LoadTestStopping_SetsStoppingStatus()
    {
        _sut.Apply(new LoadTestCreated("t1", "s1", "ten1", "Test", "", _now));
        _sut.Apply(new LoadTestStopping("t1", "ten1", "manual", _now));

        _sut.Status.Should().Be(TestStatus.Stopping);
    }

    [Fact]
    public void FullLifecycle_VersionIncrements()
    {
        _sut.Apply(new LoadTestCreated("t1", "s1", "ten1", "Test", "", _now));
        _sut.Apply(new LoadTestInitializing("t1", "ten1", 1, _now));
        _sut.Apply(new LoadTestStarted("t1", "ten1", 1, 10, _now));
        _sut.Apply(new LoadTestStopping("t1", "ten1", "done", _now));
        _sut.Apply(new LoadTestCompleted("t1", "ten1", TimeSpan.FromSeconds(10), 100, 0, true, _now));

        _sut.Version.Should().Be(5);
    }
}

