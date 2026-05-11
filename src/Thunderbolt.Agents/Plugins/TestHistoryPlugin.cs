using System.ComponentModel;
using System.Text.Json;
using Marten;
using Microsoft.SemanticKernel;
using Thunderbolt.Core.Models;
using Thunderbolt.Persistence.Projections;

namespace Thunderbolt.Agents.Plugins;

/// <summary>
/// Semantic Kernel plugin that exposes load test history data to AI agents.
/// Agents call these functions to query past test results for analysis.
/// </summary>
public sealed class TestHistoryPlugin
{
    private readonly IDocumentStore _store;
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public TestHistoryPlugin(IDocumentStore store)
    {
        _store = store;
    }

    [KernelFunction("list_recent_tests")]
    [Description("Lists recent load tests for a tenant with their summary data (status, requests, errors, duration, assertions).")]
    public async Task<string> ListRecentTestsAsync(
        [Description("The tenant ID to query tests for")] string tenantId,
        [Description("Maximum number of tests to return (default 20)")] int limit = 20)
    {
        await using var session = _store.QuerySession(tenantId);
        var tests = await session.Query<LoadTestSummary>()
            .Where(t => t.TenantId == tenantId)
            .OrderByDescending(t => t.CreatedAt)
            .Take(limit)
            .ToListAsync();

        return JsonSerializer.Serialize(tests.Select(t => new
        {
            t.Id,
            t.TestName,
            t.ScenarioId,
            Status = t.Status.ToString(),
            t.CreatedAt,
            t.StartedAt,
            t.CompletedAt,
            t.WorkerCount,
            t.TargetVirtualUsers,
            t.TotalRequests,
            t.TotalErrors,
            ErrorRate = t.TotalRequests > 0
                ? Math.Round((double)t.TotalErrors / t.TotalRequests * 100, 2)
                : 0,
            t.AssertionsPassed,
            t.DurationSeconds,
            t.FailureReason
        }), JsonOptions);
    }

    [KernelFunction("get_test_details")]
    [Description("Gets detailed information about a specific load test by its ID.")]
    public async Task<string> GetTestDetailsAsync(
        [Description("The tenant ID")] string tenantId,
        [Description("The load test ID")] string testId)
    {
        await using var session = _store.QuerySession(tenantId);
        var test = await session.Query<LoadTestSummary>()
            .FirstOrDefaultAsync(t => t.Id == testId);

        if (test is null)
            return $"Test {testId} not found.";

        return JsonSerializer.Serialize(test, JsonOptions);
    }

    [KernelFunction("get_scenario_definition")]
    [Description("Gets the scenario definition JSON for a given scenario ID. Use this to understand what steps, load profiles, and assertions a scenario has.")]
    public async Task<string> GetScenarioDefinitionAsync(
        [Description("The tenant ID")] string tenantId,
        [Description("The scenario ID")] string scenarioId)
    {
        await using var session = _store.QuerySession(tenantId);
        var scenario = await session.Query<ScenarioReadModel>()
            .FirstOrDefaultAsync(s => s.Id == scenarioId && !s.IsDeleted);

        if (scenario is null)
            return $"Scenario {scenarioId} not found.";

        return JsonSerializer.Serialize(new
        {
            scenario.Id,
            scenario.Name,
            scenario.Protocol,
            scenario.DefinitionJson,
            scenario.CreatedAt,
            scenario.UpdatedAt
        }, JsonOptions);
    }

    [KernelFunction("list_scenarios")]
    [Description("Lists all active (non-deleted) scenarios for a tenant.")]
    public async Task<string> ListScenariosAsync(
        [Description("The tenant ID")] string tenantId)
    {
        await using var session = _store.QuerySession(tenantId);
        var scenarios = await session.Query<ScenarioReadModel>()
            .Where(s => s.TenantId == tenantId && !s.IsDeleted)
            .OrderByDescending(s => s.CreatedAt)
            .ToListAsync();

        return JsonSerializer.Serialize(scenarios.Select(s => new
        {
            s.Id,
            s.Name,
            s.Protocol,
            s.CreatedAt,
            s.UpdatedAt
        }), JsonOptions);
    }

    [KernelFunction("compare_two_tests")]
    [Description("Compares two completed load tests side-by-side. Returns both test summaries and pre-computed deltas (requests, error rate, duration) for regression detection.")]
    public async Task<string> CompareTwoTestsAsync(
        [Description("The tenant ID")] string tenantId,
        [Description("The baseline (older/reference) test ID")] string baselineTestId,
        [Description("The candidate (newer) test ID")] string candidateTestId)
    {
        await using var session = _store.QuerySession(tenantId);
        var baseline = await session.Query<LoadTestSummary>()
            .FirstOrDefaultAsync(t => t.Id == baselineTestId);
        var candidate = await session.Query<LoadTestSummary>()
            .FirstOrDefaultAsync(t => t.Id == candidateTestId);

        if (baseline is null)
            return $"Baseline test {baselineTestId} not found.";
        if (candidate is null)
            return $"Candidate test {candidateTestId} not found.";

        var baselineErrorRate = baseline.TotalRequests > 0
            ? Math.Round((double)baseline.TotalErrors / baseline.TotalRequests * 100, 2)
            : 0;
        var candidateErrorRate = candidate.TotalRequests > 0
            ? Math.Round((double)candidate.TotalErrors / candidate.TotalRequests * 100, 2)
            : 0;

        return JsonSerializer.Serialize(new
        {
            Baseline = new
            {
                baseline.Id,
                baseline.TestName,
                baseline.ScenarioId,
                Status = baseline.Status.ToString(),
                baseline.CompletedAt,
                baseline.TotalRequests,
                baseline.TotalErrors,
                ErrorRate = baselineErrorRate,
                baseline.DurationSeconds,
                baseline.AssertionsPassed,
                baseline.WorkerCount,
                baseline.TargetVirtualUsers
            },
            Candidate = new
            {
                candidate.Id,
                candidate.TestName,
                candidate.ScenarioId,
                Status = candidate.Status.ToString(),
                candidate.CompletedAt,
                candidate.TotalRequests,
                candidate.TotalErrors,
                ErrorRate = candidateErrorRate,
                candidate.DurationSeconds,
                candidate.AssertionsPassed,
                candidate.WorkerCount,
                candidate.TargetVirtualUsers
            },
            Deltas = new
            {
                TotalRequests = candidate.TotalRequests - baseline.TotalRequests,
                TotalErrors = candidate.TotalErrors - baseline.TotalErrors,
                ErrorRateDelta = Math.Round(candidateErrorRate - baselineErrorRate, 2),
                DurationDelta = (baseline.DurationSeconds.HasValue && candidate.DurationSeconds.HasValue)
                    ? Math.Round(candidate.DurationSeconds.Value - baseline.DurationSeconds.Value, 2)
                    : (double?)null,
                RequestsDeltaPercent = baseline.TotalRequests > 0
                    ? Math.Round((double)(candidate.TotalRequests - baseline.TotalRequests) / baseline.TotalRequests * 100, 2)
                    : (double?)null,
                ErrorRateDeltaPercent = baselineErrorRate > 0
                    ? Math.Round((candidateErrorRate - baselineErrorRate) / baselineErrorRate * 100, 2)
                    : (double?)null
            }
        }, JsonOptions);
    }

    [KernelFunction("get_tests_for_scenario")]
    [Description("Gets all load tests that used a specific scenario, useful for historical comparison.")]
    public async Task<string> GetTestsForScenarioAsync(
        [Description("The tenant ID")] string tenantId,
        [Description("The scenario ID")] string scenarioId,
        [Description("Maximum number of tests to return")] int limit = 50)
    {
        await using var session = _store.QuerySession(tenantId);
        var tests = await session.Query<LoadTestSummary>()
            .Where(t => t.TenantId == tenantId && t.ScenarioId == scenarioId
                && t.Status == TestStatus.Completed)
            .OrderByDescending(t => t.CompletedAt)
            .Take(limit)
            .ToListAsync();

        return JsonSerializer.Serialize(tests.Select(t => new
        {
            t.Id,
            t.TestName,
            t.CompletedAt,
            t.TotalRequests,
            t.TotalErrors,
            ErrorRate = t.TotalRequests > 0
                ? Math.Round((double)t.TotalErrors / t.TotalRequests * 100, 2)
                : 0,
            t.DurationSeconds,
            t.AssertionsPassed,
            t.WorkerCount,
            t.TargetVirtualUsers
        }), JsonOptions);
    }
}

