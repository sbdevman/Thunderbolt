using FluentAssertions;
using Thunderbolt.Core.Models;
using Thunderbolt.Core.Scenarios;
using Thunderbolt.Scenarios.Assertions;

namespace Thunderbolt.Scenarios.Tests.Assertions;

public sealed class ResponseTimePercentileAssertionTests
{
    private static AssertionContext MakeContext(double p50 = 0, double p75 = 0, double p90 = 0,
        double p95 = 0, double p99 = 0) => new()
    {
        AggregatedMetrics = new MetricsBucket
        {
            WindowStart = DateTimeOffset.UtcNow, WindowSize = TimeSpan.FromSeconds(5),
            TestId = "t", ScenarioId = "s", TenantId = "t",
            P50Ms = p50, P75Ms = p75, P90Ms = p90, P95Ms = p95, P99Ms = p99
        },
        TotalRequests = 1000, TotalErrors = 0, TestDuration = TimeSpan.FromSeconds(60)
    };

    [Fact]
    public void P95_UnderThreshold_ReturnsTrue()
    {
        var assertion = new ResponseTimePercentileAssertion(95, TimeSpan.FromMilliseconds(500));
        assertion.Evaluate(MakeContext(p95: 300)).Should().BeTrue();
    }

    [Fact]
    public void P95_OverThreshold_ReturnsFalse()
    {
        var assertion = new ResponseTimePercentileAssertion(95, TimeSpan.FromMilliseconds(200));
        assertion.Evaluate(MakeContext(p95: 300)).Should().BeFalse();
    }

    [Theory]
    [InlineData(50)]
    [InlineData(75)]
    [InlineData(90)]
    [InlineData(95)]
    [InlineData(99)]
    public void AllPercentiles_UseCorrectField(double percentile)
    {
        var assertion = new ResponseTimePercentileAssertion(percentile, TimeSpan.FromMilliseconds(1000));
        var ctx = MakeContext(100, 200, 300, 400, 500);
        assertion.Evaluate(ctx).Should().BeTrue();
    }

    [Fact]
    public void UnknownPercentile_DefaultsToP95()
    {
        var assertion = new ResponseTimePercentileAssertion(42, TimeSpan.FromMilliseconds(500));
        assertion.Evaluate(MakeContext(p95: 400)).Should().BeTrue();
    }

    [Fact]
    public void Name_ContainsPercentileAndThreshold()
    {
        var assertion = new ResponseTimePercentileAssertion(95, TimeSpan.FromMilliseconds(300));
        assertion.Name.Should().Contain("P95").And.Contain("300");
    }
}

public sealed class ErrorRateAssertionTests
{
    [Fact]
    public void ZeroRequests_ReturnsTrue()
    {
        var assertion = new ErrorRateAssertion(0.01);
        var ctx = new AssertionContext
        {
            AggregatedMetrics = new MetricsBucket
            {
                WindowStart = DateTimeOffset.UtcNow, WindowSize = TimeSpan.FromSeconds(5),
                TestId = "t", ScenarioId = "s", TenantId = "t"
            },
            TotalRequests = 0, TotalErrors = 0, TestDuration = TimeSpan.FromSeconds(1)
        };
        assertion.Evaluate(ctx).Should().BeTrue();
    }

    [Fact]
    public void ErrorRateBelowMax_ReturnsTrue()
    {
        var assertion = new ErrorRateAssertion(0.05);
        var ctx = new AssertionContext
        {
            AggregatedMetrics = new MetricsBucket
            {
                WindowStart = DateTimeOffset.UtcNow, WindowSize = TimeSpan.FromSeconds(5),
                TestId = "t", ScenarioId = "s", TenantId = "t"
            },
            TotalRequests = 1000, TotalErrors = 10, TestDuration = TimeSpan.FromSeconds(60)
        };
        assertion.Evaluate(ctx).Should().BeTrue();
    }

    [Fact]
    public void ErrorRateAboveMax_ReturnsFalse()
    {
        var assertion = new ErrorRateAssertion(0.01);
        var ctx = new AssertionContext
        {
            AggregatedMetrics = new MetricsBucket
            {
                WindowStart = DateTimeOffset.UtcNow, WindowSize = TimeSpan.FromSeconds(5),
                TestId = "t", ScenarioId = "s", TenantId = "t"
            },
            TotalRequests = 100, TotalErrors = 10, TestDuration = TimeSpan.FromSeconds(60)
        };
        assertion.Evaluate(ctx).Should().BeFalse();
    }
}

public sealed class ThroughputAssertionTests
{
    [Fact]
    public void RpsAboveMin_ReturnsTrue()
    {
        var assertion = new ThroughputAssertion(100);
        var ctx = new AssertionContext
        {
            AggregatedMetrics = new MetricsBucket
            {
                WindowStart = DateTimeOffset.UtcNow, WindowSize = TimeSpan.FromSeconds(5),
                TestId = "t", ScenarioId = "s", TenantId = "t",
                RequestsPerSecond = 150
            },
            TotalRequests = 1000, TotalErrors = 0, TestDuration = TimeSpan.FromSeconds(60)
        };
        assertion.Evaluate(ctx).Should().BeTrue();
    }

    [Fact]
    public void RpsBelowMin_ReturnsFalse()
    {
        var assertion = new ThroughputAssertion(200);
        var ctx = new AssertionContext
        {
            AggregatedMetrics = new MetricsBucket
            {
                WindowStart = DateTimeOffset.UtcNow, WindowSize = TimeSpan.FromSeconds(5),
                TestId = "t", ScenarioId = "s", TenantId = "t",
                RequestsPerSecond = 150
            },
            TotalRequests = 1000, TotalErrors = 0, TestDuration = TimeSpan.FromSeconds(60)
        };
        assertion.Evaluate(ctx).Should().BeFalse();
    }
}

public sealed class CustomAssertionTests
{
    [Fact]
    public void DelegatesToPredicate()
    {
        var assertion = new CustomAssertion("custom", "desc", ctx => ctx.TotalRequests > 100);
        var ctx = new AssertionContext
        {
            AggregatedMetrics = new MetricsBucket
            {
                WindowStart = DateTimeOffset.UtcNow, WindowSize = TimeSpan.FromSeconds(5),
                TestId = "t", ScenarioId = "s", TenantId = "t"
            },
            TotalRequests = 200, TotalErrors = 0, TestDuration = TimeSpan.FromSeconds(60)
        };
        assertion.Evaluate(ctx).Should().BeTrue();
        assertion.Name.Should().Be("custom");
    }
}

public sealed class FluentAssertionBuilderTests
{

    [Fact]
    public void AssertResponseTimeP95LessThanCreatesCorrectAssertion()
    {
        var assertion = Thunderbolt.Scenarios.Assertions.Assert.ResponseTime.P95.LessThan(TimeSpan.FromMilliseconds(500));
        assertion.Should().BeOfType<ResponseTimePercentileAssertion>();
    }

    [Fact]
    public void AssertErrorRateLessThanCreatesCorrectAssertion()
    {
        var assertion = Thunderbolt.Scenarios.Assertions.Assert.ErrorRate.LessThan(0.01);
        assertion.Should().BeOfType<ErrorRateAssertion>();
    }

    [Fact]
    public void AssertThroughputAtLeastCreatesCorrectAssertion()
    {
        var assertion = Thunderbolt.Scenarios.Assertions.Assert.Throughput.AtLeast(100);
        assertion.Should().BeOfType<ThroughputAssertion>();
    }

    [Fact]
    public void AssertCustomCreatesCustomAssertion()
    {
        var assertion = Thunderbolt.Scenarios.Assertions.Assert.Custom("n", "d", _ => true);
        assertion.Should().BeOfType<CustomAssertion>();
    }

    [Theory]
    [InlineData(50)]
    [InlineData(75)]
    [InlineData(90)]
    public void AssertResponseTimeAllPercentiles(int p)
    {
        var builder = Thunderbolt.Scenarios.Assertions.Assert.ResponseTime;
        var percentileBuilder = p switch
        {
            50 => builder.P50,
            75 => builder.P75,
            90 => builder.P90,
            _ => builder.P95
        };
        var assertion = percentileBuilder.LessThan(TimeSpan.FromMilliseconds(100));
        assertion.Should().NotBeNull();
    }
}

