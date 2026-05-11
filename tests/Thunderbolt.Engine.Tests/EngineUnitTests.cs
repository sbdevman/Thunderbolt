using FluentAssertions;
using Thunderbolt.Core.Messages;
using Thunderbolt.Engine.Actors;
using Thunderbolt.Engine.Configuration;

namespace Thunderbolt.Engine.Tests;

public sealed class ThunderboltClusterOptionsTests
{
    [Fact]
    public void DefaultValues()
    {
        var opts = new ThunderboltClusterOptions();
        opts.ActorSystemName.Should().Be("thunderbolt");
        opts.Role.Should().Be("worker");
        opts.Hostname.Should().Be("0.0.0.0");
        opts.Port.Should().Be(8081);
        opts.SeedNodes.Should().BeEmpty();
        opts.UseKubernetesDiscovery.Should().BeFalse();
        opts.KubernetesLabelSelector.Should().Be("app=thunderbolt");
        opts.SplitBrainStrategy.Should().Be("keep-majority");
        opts.SplitBrainStableAfter.Should().Be(TimeSpan.FromSeconds(20));
        opts.NumberOfShards.Should().Be(100);
        opts.RememberEntities.Should().BeTrue();
        opts.PersistenceConnectionString.Should().BeEmpty();
        opts.PublicHostname.Should().BeNull();
        ThunderboltClusterOptions.SectionName.Should().Be("ThunderboltCluster");
    }

    [Fact]
    public void AllProperties_AreSettable()
    {
        var opts = new ThunderboltClusterOptions
        {
            ActorSystemName = "custom",
            Role = "coordinator",
            Hostname = "10.0.0.1",
            Port = 9000,
            PublicHostname = "node1.cluster",
            SeedNodes = new[] { "akka.tcp://custom@10.0.0.1:9000" },
            UseKubernetesDiscovery = true,
            KubernetesLabelSelector = "app=custom",
            SplitBrainStrategy = "static-quorum",
            SplitBrainStableAfter = TimeSpan.FromSeconds(30),
            NumberOfShards = 50,
            RememberEntities = false,
            PersistenceConnectionString = "Host=db;Database=test"
        };

        opts.Role.Should().Be("coordinator");
        opts.Port.Should().Be(9000);
        opts.NumberOfShards.Should().Be(50);
    }
}

public sealed class MessageExtractorTests
{
    private readonly WorkerRegionActor.MessageExtractor _extractor = new();

    [Fact]
    public void EntityId_InitializeWorkerCommand_ReturnsWorkerId()
    {
        var msg = new InitializeWorkerCommand("w1");
        _extractor.EntityId(msg).Should().Be("w1");
    }

    [Fact]
    public void EntityId_AssignWorkCommand_ReturnsWorkerId()
    {
        var msg = new AssignWorkCommand("t1", "w2", "ten", "s1", "{}", 10);
        _extractor.EntityId(msg).Should().Be("w2");
    }

    [Fact]
    public void EntityId_StopWorkCommand_ReturnsWorkerId()
    {
        var msg = new StopWorkCommand("t1", "w3", "ten");
        _extractor.EntityId(msg).Should().Be("w3");
    }

    [Fact]
    public void EntityId_WorkerHeartbeat_ReturnsWorkerId()
    {
        var msg = new WorkerHeartbeat("w4", "addr", 10, 50.0, 1024, 100);
        _extractor.EntityId(msg).Should().Be("w4");
    }

    [Fact]
    public void EntityId_UnknownMessage_Throws()
    {
        var act = () => _extractor.EntityId("unknown");
        act.Should().Throw<ArgumentException>();
    }
}

public sealed class CoordinatorActorTestExecutionStateTests
{
    [Fact]
    public void TestExecutionState_DefaultValues()
    {
        var state = new CoordinatorActor.TestExecutionState
        {
            TestId = "t1",
            ScenarioId = "s1",
            TenantId = "ten",
            ScenarioDefinitionJson = "{}"
        };

        state.Status.Should().Be(Core.Models.TestStatus.Created);
        state.Workers.Should().BeEmpty();
        state.TotalRequests.Should().Be(0);
        state.TotalErrors.Should().Be(0);
        state.TargetVirtualUsers.Should().Be(0);
        state.LatestBucket.Should().BeNull();
        state.AutoStopTimer.Should().BeNull();
    }

    [Fact]
    public void WorkerAssignment_Properties()
    {
        var assignment = new CoordinatorActor.WorkerAssignment
        {
            WorkerId = "w1",
            AssignedVirtualUsers = 50
        };

        assignment.WorkerId.Should().Be("w1");
        assignment.AssignedVirtualUsers.Should().Be(50);
        assignment.ActiveVirtualUsers.Should().Be(0);
    }
}

