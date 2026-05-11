using FluentAssertions;
using Thunderbolt.Metrics.Configuration;

namespace Thunderbolt.Metrics.Tests;

public sealed class InfluxDbOptionsTests
{
    [Fact]
    public void DefaultValues()
    {
        var opts = new InfluxDbOptions();
        opts.Url.Should().Be("http://localhost:8086");
        opts.Token.Should().BeEmpty();
        opts.Organization.Should().Be("thunderbolt");
        opts.Bucket.Should().Be("thunderbolt-metrics");
        opts.BatchSize.Should().Be(5000);
        opts.FlushIntervalMs.Should().Be(1000);
        opts.EnableGzip.Should().BeTrue();
        opts.RetentionPolicy.Should().Be("infinite");
        InfluxDbOptions.SectionName.Should().Be("InfluxDb");
    }

    [Fact]
    public void Properties_AreSettable()
    {
        var opts = new InfluxDbOptions
        {
            Url = "http://influx:8086",
            Token = "my-token",
            Organization = "org",
            Bucket = "bucket",
            BatchSize = 1000,
            FlushIntervalMs = 500,
            EnableGzip = false,
            RetentionPolicy = "30d"
        };

        opts.Url.Should().Be("http://influx:8086");
        opts.Token.Should().Be("my-token");
        opts.BatchSize.Should().Be(1000);
        opts.EnableGzip.Should().BeFalse();
    }
}

