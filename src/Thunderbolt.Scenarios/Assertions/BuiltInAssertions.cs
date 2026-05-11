#pragma warning disable CA1822 // Fluent builder instances require non-static members for chaining API

using Thunderbolt.Core.Scenarios;

namespace Thunderbolt.Scenarios.Assertions;

public sealed class ResponseTimePercentileAssertion : IAssertion
{
    public string Name { get; }
    public string Description { get; }
    private readonly double _percentile;
    private readonly TimeSpan _maxDuration;

    public ResponseTimePercentileAssertion(double percentile, TimeSpan maxDuration)
    {
        _percentile = percentile;
        _maxDuration = maxDuration;
        Name = $"P{percentile} < {maxDuration.TotalMilliseconds}ms";
        Description = $"Response time at P{percentile} must be less than {maxDuration.TotalMilliseconds}ms";
    }

    public bool Evaluate(AssertionContext context)
    {
        var value = _percentile switch
        {
            50 => context.AggregatedMetrics.P50Ms,
            75 => context.AggregatedMetrics.P75Ms,
            90 => context.AggregatedMetrics.P90Ms,
            95 => context.AggregatedMetrics.P95Ms,
            99 => context.AggregatedMetrics.P99Ms,
            _ => context.AggregatedMetrics.P95Ms
        };
        return value <= _maxDuration.TotalMilliseconds;
    }
}

public sealed class ErrorRateAssertion : IAssertion
{
    public string Name { get; }
    public string Description { get; }
    private readonly double _maxErrorRate;

    public ErrorRateAssertion(double maxErrorRate)
    {
        _maxErrorRate = maxErrorRate;
        Name = $"Error rate < {maxErrorRate * 100}%";
        Description = $"Error rate must be less than {maxErrorRate * 100}%";
    }

    public bool Evaluate(AssertionContext context)
    {
        if (context.TotalRequests == 0)
        {
            return true;
        }

        var errorRate = (double)context.TotalErrors / context.TotalRequests;
        return errorRate <= _maxErrorRate;
    }
}

public sealed class ThroughputAssertion : IAssertion
{
    public string Name { get; }
    public string Description { get; }
    private readonly double _minRps;

    public ThroughputAssertion(double minRequestsPerSecond)
    {
        _minRps = minRequestsPerSecond;
        Name = $"RPS >= {minRequestsPerSecond}";
        Description = $"Throughput must be at least {minRequestsPerSecond} requests/second";
    }

    public bool Evaluate(AssertionContext context)
    {
        return context.AggregatedMetrics.RequestsPerSecond >= _minRps;
    }
}

public sealed class CustomAssertion : IAssertion
{
    public string Name { get; }
    public string Description { get; }
    private readonly Func<AssertionContext, bool> _predicate;

    public CustomAssertion(string name, string description, Func<AssertionContext, bool> predicate)
    {
        Name = name;
        Description = description;
        _predicate = predicate;
    }

    public bool Evaluate(AssertionContext context) => _predicate(context);
}

/// <summary>
/// Fluent entry point for creating assertions.
/// </summary>
public static class Assert
{
    public static ResponseTimeAssertionBuilder ResponseTime => new();
    public static ErrorRateAssertionBuilder ErrorRate => new();
    public static ThroughputAssertionBuilder Throughput => new();

    public static IAssertion Custom(string name, string description, Func<AssertionContext, bool> predicate) =>
        new CustomAssertion(name, description, predicate);
}

public sealed class ResponseTimeAssertionBuilder
{
    public PercentileAssertionBuilder P50 => new(50);
    public PercentileAssertionBuilder P75 => new(75);
    public PercentileAssertionBuilder P90 => new(90);
    public PercentileAssertionBuilder P95 => new(95);
    public PercentileAssertionBuilder P99 => new(99);
}

public sealed class PercentileAssertionBuilder
{
    private readonly double _percentile;
    public PercentileAssertionBuilder(double percentile) => _percentile = percentile;

    public IAssertion LessThan(TimeSpan duration) =>
        new ResponseTimePercentileAssertion(_percentile, duration);
}

public sealed class ErrorRateAssertionBuilder
{
    public IAssertion LessThan(double rate) => new ErrorRateAssertion(rate);
}

public sealed class ThroughputAssertionBuilder
{
    public IAssertion AtLeast(double rps) => new ThroughputAssertion(rps);
}
