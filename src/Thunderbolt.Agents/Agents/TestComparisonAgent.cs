using Marten;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.Agents;
using Microsoft.SemanticKernel.ChatCompletion;
using Thunderbolt.Agents.Configuration;
using Thunderbolt.Core.Models;
using Thunderbolt.Metrics.Queries;
using Thunderbolt.Persistence.Projections;

namespace Thunderbolt.Agents.Agents;

/// <summary>
/// AI agent that compares two completed load test results and produces a detailed
/// comparison report with regression/improvement detection. Combines structured
/// numeric comparison (human-readable table) with AI narrative analysis.
/// </summary>
public sealed class TestComparisonAgent
{
    private readonly Kernel _kernel;
    private readonly AiOptions _options;
    private readonly IDocumentStore _store;
    private readonly InfluxMetricsQueryService _metricsQuery;
    private readonly ILogger<TestComparisonAgent> _logger;

    private const string SystemPrompt = """
        You are a senior performance engineer comparing two load test runs for the Thunderbolt platform.

        Your job:
        1. Use compare_two_tests to fetch side-by-side summaries and pre-computed deltas for the
           baseline (older/reference) and candidate (newer) test.
        2. If both tests have time ranges (StartedAt to CompletedAt), use get_test_metrics for each
           to fetch time-series latency percentiles and throughput data.
        3. Produce a structured comparison report.

        Report format:

        ## Executive Summary
        One paragraph: did performance improve, regress, or stay stable? Call out the single
        most important change.

        ## Side-by-Side Metrics
        A markdown table comparing:
        | Metric              | Baseline       | Candidate      | Delta   | Verdict       |
        Include: Total Requests, Error Rate (%), P50/P90/P95/P99 latency (ms), RPS,
        Duration (s), Workers, Virtual Users, Assertions Passed.
        Mark each row as ✅ Improved, ⚠️ Regressed, or ➖ Unchanged (within 5% tolerance).

        ## Regression Analysis
        Detail any metrics that got worse, with severity (minor / moderate / critical)
        based on magnitude of change.

        ## Improvement Analysis
        Detail any metrics that got better, noting significance.

        ## Root Cause Hypotheses
        If regressions exist, suggest possible causes (e.g., increased load, code changes,
        infrastructure differences, different worker counts).

        ## Recommendations
        Concrete next steps for the engineering team.

        Rules:
        - Use precise numbers from the data. Never fabricate metrics.
        - If time-series data is unavailable, note it and work with summary data only.
        - If the two tests used different scenarios, warn that comparison may not be meaningful.
        """;

    public TestComparisonAgent(
        Kernel kernel,
        AiOptions options,
        IDocumentStore store,
        InfluxMetricsQueryService metricsQuery,
        ILogger<TestComparisonAgent> logger)
    {
        _kernel = kernel;
        _options = options;
        _store = store;
        _metricsQuery = metricsQuery;
        _logger = logger;
    }

    /// <summary>
    /// Compares two test runs, returning both a structured numeric comparison
    /// (for dashboard tables) and an AI-generated narrative report.
    /// </summary>
    public async Task<ComparisonResult> CompareAsync(
        string baselineTestId,
        string candidateTestId,
        string tenantId,
        CancellationToken ct = default)
    {
        _logger.LogInformation(
            "TestComparisonAgent comparing baseline {BaselineId} vs candidate {CandidateId} for tenant {TenantId}",
            baselineTestId, candidateTestId, tenantId);

        // Check if AI chat completion service is available
        var chatService = _kernel.GetAllServices<IChatCompletionService>().FirstOrDefault();
        if (chatService is null)
        {
            _logger.LogWarning("AI chat completion service is not configured. Cannot compare tests");
            var fallbackComparison = await BuildHumanComparisonAsync(baselineTestId, candidateTestId, tenantId, ct);
            return new ComparisonResult
            {
                BaselineTestId = baselineTestId,
                CandidateTestId = candidateTestId,
                TenantId = tenantId,
                Report = "AI service is not configured. Please configure the AI provider " +
                         "(Thunderbolt:Ai section in appsettings) with a valid Endpoint and ApiKey. " +
                         "Structured comparison data is still available below.",
                HumanComparison = fallbackComparison,
                GeneratedAt = DateTimeOffset.UtcNow
            };
        }

        // ── Build the structured (human) comparison first ──
        var humanComparison = await BuildHumanComparisonAsync(baselineTestId, candidateTestId, tenantId, ct);

        // ── AI narrative comparison ──
        var agent = new ChatCompletionAgent
        {
            Name = "TestComparator",
            Instructions = SystemPrompt,
            Kernel = _kernel,
            Arguments = new KernelArguments(
                new PromptExecutionSettings
                {
                    FunctionChoiceBehavior = FunctionChoiceBehavior.Auto()
                })
        };

        var history = new ChatHistory();
        history.AddUserMessage(
            $"Compare load test baseline '{baselineTestId}' against candidate '{candidateTestId}' " +
            $"for tenant '{tenantId}'. " +
            "Fetch all relevant data using the available tools and produce a complete comparison report.");

        var response = string.Empty;
        await foreach (var chunk in agent.InvokeAsync(history, cancellationToken: ct))
        {
            response += chunk.Message.Content;
        }

        _logger.LogInformation(
            "TestComparisonAgent produced comparison report ({Length} chars) for {BaselineId} vs {CandidateId}",
            response.Length, baselineTestId, candidateTestId);

        return new ComparisonResult
        {
            BaselineTestId = baselineTestId,
            CandidateTestId = candidateTestId,
            TenantId = tenantId,
            Report = response,
            HumanComparison = humanComparison,
            GeneratedAt = DateTimeOffset.UtcNow
        };
    }

    /// <summary>
    /// Builds a structured, numeric comparison from Marten read models and InfluxDB metrics.
    /// This powers the dashboard side-by-side table independently of the AI narrative.
    /// </summary>
    private async Task<ComparisonData> BuildHumanComparisonAsync(
        string baselineTestId,
        string candidateTestId,
        string tenantId,
        CancellationToken ct)
    {
        await using var session = _store.QuerySession(tenantId);

        var baseline = await session.Query<LoadTestSummary>()
            .FirstOrDefaultAsync(t => t.Id == baselineTestId, ct);
        var candidate = await session.Query<LoadTestSummary>()
            .FirstOrDefaultAsync(t => t.Id == candidateTestId, ct);

        if (baseline is null || candidate is null)
        {
            return new ComparisonData
            {
                BaselineTestName = baseline?.TestName ?? baselineTestId,
                CandidateTestName = candidate?.TestName ?? candidateTestId,
                SameScenario = false
            };
        }

        // Fetch latest metrics from InfluxDB for latency percentiles
        var baselineMetrics = await TryGetMetrics(baseline, tenantId, ct);
        var candidateMetrics = await TryGetMetrics(candidate, tenantId, ct);

        var baseErrorRate = baseline.TotalRequests > 0
            ? Math.Round((double)baseline.TotalErrors / baseline.TotalRequests * 100, 2)
            : 0;
        var candErrorRate = candidate.TotalRequests > 0
            ? Math.Round((double)candidate.TotalErrors / candidate.TotalRequests * 100, 2)
            : 0;

        return new ComparisonData
        {
            BaselineTestName = baseline.TestName,
            CandidateTestName = candidate.TestName,
            SameScenario = baseline.ScenarioId == candidate.ScenarioId,
            ScenarioId = baseline.ScenarioId == candidate.ScenarioId ? baseline.ScenarioId : null,

            BaselineTotalRequests = baseline.TotalRequests,
            CandidateTotalRequests = candidate.TotalRequests,

            BaselineErrorRate = baseErrorRate,
            CandidateErrorRate = candErrorRate,

            BaselineDurationSeconds = baseline.DurationSeconds,
            CandidateDurationSeconds = candidate.DurationSeconds,

            BaselineWorkerCount = baseline.WorkerCount,
            CandidateWorkerCount = candidate.WorkerCount,

            BaselineVirtualUsers = baseline.TargetVirtualUsers,
            CandidateVirtualUsers = candidate.TargetVirtualUsers,

            BaselineAssertionsPassed = baseline.AssertionsPassed,
            CandidateAssertionsPassed = candidate.AssertionsPassed,

            // Latency percentiles from InfluxDB (may be null)
            BaselineP50Ms = baselineMetrics?.P50Ms,
            CandidateP50Ms = candidateMetrics?.P50Ms,
            BaselineP90Ms = baselineMetrics?.P90Ms,
            CandidateP90Ms = candidateMetrics?.P90Ms,
            BaselineP95Ms = baselineMetrics?.P95Ms,
            CandidateP95Ms = candidateMetrics?.P95Ms,
            BaselineP99Ms = baselineMetrics?.P99Ms,
            CandidateP99Ms = candidateMetrics?.P99Ms,
            BaselineRps = baselineMetrics?.RequestsPerSecond,
            CandidateRps = candidateMetrics?.RequestsPerSecond
        };
    }

    private async Task<MetricsBucket?> TryGetMetrics(LoadTestSummary test, string tenantId, CancellationToken ct)
    {
        try
        {
            return await _metricsQuery.GetLatestMetricsAsync(test.Id, tenantId, ct);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to fetch metrics for test {TestId}", test.Id);
            return null;
        }
    }
}

// ─── Result Models ─────────────────────────────────────────────────

/// <summary>
/// Full comparison result containing both the AI narrative and structured human-readable data.
/// </summary>
public sealed class ComparisonResult
{
    public required string BaselineTestId { get; init; }
    public required string CandidateTestId { get; init; }
    public required string TenantId { get; init; }

    /// <summary>AI-generated markdown comparison report.</summary>
    public required string Report { get; init; }

    /// <summary>Structured numeric comparison for dashboard tables.</summary>
    public required ComparisonData HumanComparison { get; init; }

    public required DateTimeOffset GeneratedAt { get; init; }
}

/// <summary>
/// Structured side-by-side comparison data for rendering in the dashboard.
/// Each metric has a baseline value, candidate value; the UI computes deltas and color-codes them.
/// </summary>
public sealed class ComparisonData
{
    public string BaselineTestName { get; init; } = string.Empty;
    public string CandidateTestName { get; init; } = string.Empty;
    public bool SameScenario { get; init; }
    public string? ScenarioId { get; init; }

    // ── Summary metrics ──
    public long BaselineTotalRequests { get; init; }
    public long CandidateTotalRequests { get; init; }

    public double BaselineErrorRate { get; init; }
    public double CandidateErrorRate { get; init; }

    public double? BaselineDurationSeconds { get; init; }
    public double? CandidateDurationSeconds { get; init; }

    public int BaselineWorkerCount { get; init; }
    public int CandidateWorkerCount { get; init; }

    public int BaselineVirtualUsers { get; init; }
    public int CandidateVirtualUsers { get; init; }

    public bool? BaselineAssertionsPassed { get; init; }
    public bool? CandidateAssertionsPassed { get; init; }

    // ── Latency percentiles (from InfluxDB, nullable) ──
    public double? BaselineP50Ms { get; init; }
    public double? CandidateP50Ms { get; init; }

    public double? BaselineP90Ms { get; init; }
    public double? CandidateP90Ms { get; init; }

    public double? BaselineP95Ms { get; init; }
    public double? CandidateP95Ms { get; init; }

    public double? BaselineP99Ms { get; init; }
    public double? CandidateP99Ms { get; init; }

    // ── Throughput ──
    public double? BaselineRps { get; init; }
    public double? CandidateRps { get; init; }
}

