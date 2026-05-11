using FluentAssertions;
using Thunderbolt.Core.Events;
using Thunderbolt.Core.Models;

namespace Thunderbolt.Core.Tests.Events;

public sealed class DomainEventsTests
{
    private readonly DateTimeOffset _now = DateTimeOffset.UtcNow;

    [Fact]
    public void LoadTestCreated_ImplementsIThunderboltEvent()
    {
        IThunderboltEvent e = new LoadTestCreated("t1", "s1", "ten", "Test", "Desc", _now);
        e.OccurredAt.Should().Be(_now);
        e.TenantId.Should().Be("ten");
    }

    [Fact]
    public void LoadTestCompleted_DefaultOptionalFields_AreZero()
    {
        var e = new LoadTestCompleted("t1", "ten", TimeSpan.FromSeconds(1), 100, 0, true, _now);
        e.WorkerCount.Should().Be(0);
        e.TargetVirtualUsers.Should().Be(0);
        e.AvgMs.Should().Be(0);
        e.P99Ms.Should().Be(0);
    }

    [Fact]
    public void ScenarioRegistered_RecordEquality()
    {
        var a = new ScenarioRegistered("s1", "t1", "Name", "http", "{}", _now);
        var b = new ScenarioRegistered("s1", "t1", "Name", "http", "{}", _now);
        a.Should().Be(b);
    }

    [Fact]
    public void WorkerJoined_HasRolesArray()
    {
        var e = new WorkerJoined("w1", "t1", "addr", new[] { "worker", "metrics" }, _now);
        e.Roles.Should().HaveCount(2);
    }

    [Fact]
    public void VirtualUserCompleted_HasDuration()
    {
        var e = new VirtualUserCompleted("vu1", "t1", "w1", "ten", 100,
            TimeSpan.FromMinutes(5), _now);
        e.TotalIterations.Should().Be(100);
        e.TotalDuration.Should().Be(TimeSpan.FromMinutes(5));
    }

    [Fact]
    public void MetricRecorded_ContainsMetricPoint()
    {
        var point = new MetricPoint
        {
            Timestamp = _now, TestId = "t1", ScenarioId = "s1",
            TenantId = "ten", WorkerId = "w1", Protocol = "http",
            Endpoint = "/api", Method = "GET", StatusCode = 200,
            DurationMs = 42.0
        };
        var e = new MetricRecorded("t1", "ten", point, _now);
        e.Point.DurationMs.Should().Be(42.0);
    }

    [Fact]
    public void TenantCreated_RecordProperties()
    {
        var e = new TenantCreated("t1", "Acme", "a@b.com", _now);
        e.TenantId.Should().Be("t1");
        e.Name.Should().Be("Acme");
        e.AdminEmail.Should().Be("a@b.com");
    }
}

