using Thunderbolt.Core.Models;

namespace Thunderbolt.Core.Scenarios;

/// <summary>
/// A step in a load test scenario (e.g., send HTTP GET, wait, assert).
/// </summary>
public interface IStep
{
    string Name { get; }
    string Protocol { get; }
    TimeSpan? ThinkTime { get; }
    Task<StepResult> ExecuteAsync(ScenarioExecutionContext context, CancellationToken ct = default);
}

/// <summary>
/// Result of executing a single step.
/// </summary>
public sealed record StepResult
{
    public required string StepName { get; init; }
    public required bool Success { get; init; }
    public required double DurationMs { get; init; }
    public int StatusCode { get; init; }
    public string? ErrorMessage { get; init; }
    public Dictionary<string, object> Data { get; init; } = new();
}

/// <summary>
/// Context available during scenario step execution.
/// </summary>
public sealed class ScenarioExecutionContext
{
    public required string TestId { get; init; }
    public required string ScenarioId { get; init; }
    public required string VirtualUserId { get; init; }
    public required string TenantId { get; init; }
    public int Iteration { get; set; }
    public Dictionary<string, object> Variables { get; init; } = new();
    public required IServiceProvider Services { get; init; }
}

/// <summary>
/// Defines how virtual users are ramped up/down during a test.
/// </summary>
public interface ILoadProfile
{
    LoadProfileType Type { get; }
    TimeSpan TotalDuration { get; }

    /// <summary>
    /// Returns the target number of virtual users at the given elapsed time.
    /// </summary>
    int GetTargetUserCount(TimeSpan elapsed);
}

/// <summary>
/// A complete load test scenario definition.
/// </summary>
public interface IScenario
{
    string Id { get; }
    string Name { get; }
    string Description { get; }
    ILoadProfile LoadProfile { get; }
    IReadOnlyList<IStep> Steps { get; }
    IReadOnlyList<IAssertion> Assertions { get; }
    IDataFeeder? DataFeeder { get; }
}

/// <summary>
/// An assertion that validates test results.
/// </summary>
public interface IAssertion
{
    string Name { get; }
    string Description { get; }
    bool Evaluate(AssertionContext context);
}

/// <summary>
/// Context provided to assertions for evaluation.
/// </summary>
public sealed class AssertionContext
{
    public required MetricsBucket AggregatedMetrics { get; init; }
    public required long TotalRequests { get; init; }
    public required long TotalErrors { get; init; }
    public required TimeSpan TestDuration { get; init; }
}

/// <summary>
/// Provides data for parameterized virtual user execution.
/// </summary>
public interface IDataFeeder
{
    string Name { get; }
    Dictionary<string, object> GetNext();
    void Reset();
}
