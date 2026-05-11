using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.Agents;
using Microsoft.SemanticKernel.ChatCompletion;
using Thunderbolt.Agents.Configuration;

namespace Thunderbolt.Agents.Agents;

/// <summary>
/// AI agent that analyzes completed load test results and produces actionable performance insights.
/// Uses function calling to autonomously query metrics and test history data.
/// </summary>
public sealed class MetricsAnalystAgent
{
    private readonly Kernel _kernel;
    private readonly AiOptions _options;
    private readonly ILogger<MetricsAnalystAgent> _logger;

    private const string SystemPrompt = """
        You are a senior performance engineer analyzing load test results for the Thunderbolt platform.

        Your job:
        1. Use get_test_details to fetch the test summary.
        2. If the test has a time range (StartedAt to CompletedAt), use get_test_metrics to fetch
           time-series data for that period.
        3. Use get_latest_metrics for the most recent snapshot.
        4. Optionally use get_tests_for_scenario to compare with historical runs of the same scenario.

        Produce a structured performance analysis report with these sections:

        ## Executive Summary
        One-paragraph overview of the test outcome.

        ## Key Metrics
        Table of: Total Requests, Error Rate, P50/P90/P95/P99 latencies, RPS, Duration.

        ## Performance Analysis
        - Latency distribution analysis (are P99 outliers bad?)
        - Throughput sustainability (did RPS degrade over time?)
        - Error pattern analysis (were errors concentrated or distributed?)

        ## Anomalies & Warnings
        Flag anything concerning: latency spikes, error rate increases, throughput degradation.

        ## Historical Comparison
        If prior test data is available, compare this run vs previous runs.

        ## Recommendations
        Concrete, actionable suggestions for the engineering team.

        Use precise numbers from the data. Do not make up metrics.
        If data is unavailable for a section, say so explicitly.
        """;

    public MetricsAnalystAgent(Kernel kernel, AiOptions options, ILogger<MetricsAnalystAgent> logger)
    {
        _kernel = kernel;
        _options = options;
        _logger = logger;
    }

    public async Task<AnalysisResult> AnalyzeTestAsync(
        string testId,
        string tenantId,
        CancellationToken ct = default)
    {
        _logger.LogInformation("MetricsAnalystAgent analyzing test {TestId} for tenant {TenantId}",
            testId, tenantId);

        // Check if AI chat completion service is available
        var chatService = _kernel.GetAllServices<IChatCompletionService>().FirstOrDefault();
        if (chatService is null)
        {
            _logger.LogWarning("AI chat completion service is not configured. Cannot analyze test");
            return new AnalysisResult
            {
                TestId = testId,
                TenantId = tenantId,
                Report = "AI service is not configured. Please configure the AI provider " +
                         "(Thunderbolt:Ai section in appsettings) with a valid Endpoint and ApiKey.",
                GeneratedAt = DateTimeOffset.UtcNow
            };
        }

        var agent = new ChatCompletionAgent
        {
            Name = "MetricsAnalyst",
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
            $"Analyze load test '{testId}' for tenant '{tenantId}'. " +
            "Fetch all relevant data using the available tools and produce a complete performance report.");

        var response = string.Empty;
        await foreach (var chunk in agent.InvokeAsync(history, cancellationToken: ct))
        {
            response += chunk.Message.Content;
        }

        _logger.LogInformation("MetricsAnalystAgent produced report for test {TestId} ({Length} chars)",
            testId, response.Length);

        return new AnalysisResult
        {
            TestId = testId,
            TenantId = tenantId,
            Report = response,
            GeneratedAt = DateTimeOffset.UtcNow
        };
    }
}

public sealed class AnalysisResult
{
    public required string TestId { get; init; }
    public required string TenantId { get; init; }
    public required string Report { get; init; }
    public required DateTimeOffset GeneratedAt { get; init; }
}
