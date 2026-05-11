using FluentAssertions;
using Thunderbolt.Core.Models;

namespace Thunderbolt.Core.Tests.Models;

public sealed class MetricModelsTests
{
    [Fact]
    public void MetricPoint_RequiredAndOptionalProperties()
    {
        var point = new MetricPoint
        {
            Timestamp = DateTimeOffset.UtcNow,
            TestId = "t1",
            ScenarioId = "s1",
            TenantId = "ten",
            WorkerId = "w1",
            Protocol = "http",
            Endpoint = "/api",
            Method = "GET",
            StatusCode = 200,
            DurationMs = 50.5
        };

        point.TtfbMs.Should().Be(0);
        point.ConnectMs.Should().Be(0);
        point.TlsMs.Should().Be(0);
        point.BytesSent.Should().Be(0);
        point.BytesReceived.Should().Be(0);
        point.IsError.Should().BeFalse();
        point.ErrorMessage.Should().BeNull();
    }

    [Fact]
    public void MetricsBucket_DefaultValues()
    {
        var bucket = new MetricsBucket
        {
            WindowStart = DateTimeOffset.UtcNow,
            WindowSize = TimeSpan.FromSeconds(5),
            TestId = "t1",
            ScenarioId = "s1",
            TenantId = "ten"
        };

        bucket.TotalRequests.Should().Be(0);
        bucket.ErrorCount.Should().Be(0);
        bucket.RequestsPerSecond.Should().Be(0);
        bucket.ActiveVirtualUsers.Should().Be(0);
    }

    [Fact]
    public void WorkerHealthSnapshot_DefaultStatus()
    {
        var snap = new WorkerHealthSnapshot
        {
            WorkerId = "w1",
            NodeAddress = "addr",
            Timestamp = DateTimeOffset.UtcNow
        };

        snap.Status.Should().Be(WorkerStatus.Joining);
        snap.CpuPercent.Should().Be(0);
    }
}

public sealed class EnumsTests
{
    [Theory]
    [InlineData(TestStatus.Created)]
    [InlineData(TestStatus.Initializing)]
    [InlineData(TestStatus.Running)]
    [InlineData(TestStatus.Stopping)]
    [InlineData(TestStatus.Completed)]
    [InlineData(TestStatus.Failed)]
    [InlineData(TestStatus.Cancelled)]
    public void TestStatus_AllValues_AreDefined(TestStatus status)
    {
        Enum.IsDefined(status).Should().BeTrue();
    }

    [Fact]
    public void LoadProfileType_HasExpectedValues()
    {
        Enum.GetValues<LoadProfileType>().Should().HaveCount(5);
    }

    [Fact]
    public void ProtocolType_HasExpectedValues()
    {
        Enum.GetValues<ProtocolType>().Should().HaveCount(8);
    }

    [Fact]
    public void WorkerStatus_HasExpectedValues()
    {
        Enum.GetValues<WorkerStatus>().Should().HaveCount(5);
    }

    [Fact]
    public void VirtualUserStatus_HasExpectedValues()
    {
        Enum.GetValues<VirtualUserStatus>().Should().HaveCount(4);
    }
}

