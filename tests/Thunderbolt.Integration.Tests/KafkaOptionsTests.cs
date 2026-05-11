using FluentAssertions;
using Thunderbolt.Streaming.Configuration;

namespace Thunderbolt.Integration.Tests;

public sealed class KafkaOptionsTests
{
    [Fact]
    public void DefaultValues()
    {
        var opts = new KafkaOptions();
        opts.BootstrapServers.Should().Be("localhost:9092");
        opts.GroupId.Should().Be("thunderbolt");
        opts.TestsTopic.Should().Be("thunderbolt.tests");
        opts.MetricsTopic.Should().Be("thunderbolt.metrics");
        opts.WorkersTopic.Should().Be("thunderbolt.workers");
        opts.SecurityProtocol.Should().Be("Plaintext");
        opts.SaslMechanism.Should().BeNull();
        opts.MessageTimeoutMs.Should().Be(5000);
        opts.BatchSize.Should().Be(100);
        KafkaOptions.SectionName.Should().Be("Kafka");
    }
}

