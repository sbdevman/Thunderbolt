using FluentAssertions;
using Thunderbolt.Core.Messages;
using Thunderbolt.Core.Models;

namespace Thunderbolt.Core.Tests.Messages;

public sealed class ActorMessagesTests
{
    [Fact]
    public void CommandAck_Ok_ReturnsSuccessTrue()
    {
        var ack = CommandAck.Ok("cmd-1");
        ack.Success.Should().BeTrue();
        ack.CommandId.Should().Be("cmd-1");
        ack.ErrorMessage.Should().BeNull();
    }

    [Fact]
    public void CommandAck_Fail_ReturnsSuccessFalse()
    {
        var ack = CommandAck.Fail("cmd-2", "something broke");
        ack.Success.Should().BeFalse();
        ack.CommandId.Should().Be("cmd-2");
        ack.ErrorMessage.Should().Be("something broke");
    }

    [Fact]
    public void StartLoadTestCommand_RecordEquality()
    {
        var a = new StartLoadTestCommand("t1", "s1", "ten", "Name", "Desc", "{}");
        var b = new StartLoadTestCommand("t1", "s1", "ten", "Name", "Desc", "{}");
        a.Should().Be(b);
    }

    [Fact]
    public void TestStatusResponse_ConstructsCorrectly()
    {
        var bucket = new MetricsBucket
        {
            WindowStart = DateTimeOffset.UtcNow,
            WindowSize = TimeSpan.FromSeconds(5),
            TestId = "t1",
            ScenarioId = "s1",
            TenantId = "ten"
        };

        var resp = new TestStatusResponse("t1", TestStatus.Running, 2, 50, 1000, 5,
            TimeSpan.FromSeconds(30), bucket);

        resp.TestId.Should().Be("t1");
        resp.Status.Should().Be(TestStatus.Running);
        resp.ActiveWorkers.Should().Be(2);
        resp.ActiveVirtualUsers.Should().Be(50);
        resp.LatestMetrics.Should().NotBeNull();
    }

    [Fact]
    public void FlushMetricsCommand_RecordEquality()
    {
        var a = new FlushMetricsCommand();
        var b = new FlushMetricsCommand();
        a.Should().Be(b);
    }

    [Fact]
    public void TestProgressUpdate_WithNullBucket_Works()
    {
        var update = new TestProgressUpdate("t1", "ten", 10, 500, 2, 100.0, null);
        update.LatestBucket.Should().BeNull();
        update.ActiveVirtualUsers.Should().Be(10);
    }

    [Fact]
    public void WorkerRegistered_RecordEquality()
    {
        var a = new WorkerRegistered("w1", "addr");
        var b = new WorkerRegistered("w1", "addr");
        a.Should().Be(b);
    }
}

