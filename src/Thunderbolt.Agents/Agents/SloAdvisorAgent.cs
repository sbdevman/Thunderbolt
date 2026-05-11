using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.Agents;
using Microsoft.SemanticKernel.ChatCompletion;
using Thunderbolt.Agents.Configuration;

namespace Thunderbolt.Agents.Agents;

/// <summary>
/// AI agent that analyzes historical test data for a scenario and recommends SLO thresholds
/// (assertions) based on observed baselines.
/// </summary>
public sealed class SloAdvisorAgent
{
    private readonly Kernel _kernel;
    private readonly AiOptions _options;
    private readonly ILogger<SloAdvisorAgent> _logger;

    private const string SystemPrompt = """
        You are an SRE/SLO expert advising on performance thresholds for load test assertions
        in the Thunderbolt platform.

        Your job:
        1. Use get_tests_for_scenario to fetch historical completed tests for the given scenario.
        2. Use get_test_metrics to fetch detailed metrics for the most recent 2-3 tests.
        3. Analyze the baseline performance across multiple runs.
        4. Recommend assertion thresholds that are realistic but meaningful.

        Guidelines for recommendations:
        - P95 latency assertion: set at ~1.3x the observed P95 median across runs (headroom for variance).
        - P99 latency assertion: set at ~1.5x the observed P99 median.
        - Error rate: typically recommend < 1% unless the baseline shows higher inherent error rates.
        - Throughput (RPS): set at ~0.8x the observed minimum RPS (conservative floor).
        - If fewer than 3 historical runs exist, warn about low confidence.

        Return a structured response:

        ## Baseline Analysis
        Summary of observed performance across N historical runs.

        ## Recommended Assertions
        A JSON array of assertion objects compatible with the Thunderbolt schema:
        ```json
        [
          { "type": "response_time_percentile", "percentile": 95, "maxMs": <value> },
          { "type": "response_time_percentile", "percentile": 99, "maxMs": <value> },
          { "type": "error_rate", "maxErrorRate": <value> },
          { "type": "throughput", "minRps": <value> }
        ]
        ```

        ## Confidence Level
        High / Medium / Low based on data availability.

        ## Rationale
        Why each threshold was chosen, with reference to the actual data.
        """;

    public SloAdvisorAgent(Kernel kernel, AiOptions options, ILogger<SloAdvisorAgent> logger)
    {
        _kernel = kernel;
        _options = options;
        _logger = logger;
    }

    public async Task<SloRecommendation> RecommendAsync(
        string scenarioId,
        string tenantId,
        CancellationToken ct = default)
    {
        _logger.LogInformation("SloAdvisorAgent analyzing scenario {ScenarioId} for tenant {TenantId}",
            scenarioId, tenantId);

        // Check if AI chat completion service is available
        var chatService = _kernel.GetAllServices<IChatCompletionService>().FirstOrDefault();
        if (chatService is null)
        {
            _logger.LogWarning("AI chat completion service is not configured. Cannot recommend SLOs");
            return new SloRecommendation
            {
                ScenarioId = scenarioId,
                TenantId = tenantId,
                Report = "AI service is not configured. Please configure the AI provider " +
                         "(Thunderbolt:Ai section in appsettings) with a valid Endpoint and ApiKey.",
                GeneratedAt = DateTimeOffset.UtcNow
            };
        }

        var agent = new ChatCompletionAgent
        {
            Name = "SloAdvisor",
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
            $"Analyze historical performance data for scenario '{scenarioId}' " +
            $"in tenant '{tenantId}' and recommend SLO assertion thresholds.");

        var response = string.Empty;
        await foreach (var chunk in agent.InvokeAsync(history, cancellationToken: ct))
        {
            response += chunk.Message.Content;
        }

        _logger.LogInformation("SloAdvisorAgent produced recommendations for scenario {ScenarioId}",
            scenarioId);

        return new SloRecommendation
        {
            ScenarioId = scenarioId,
            TenantId = tenantId,
            Report = response,
            GeneratedAt = DateTimeOffset.UtcNow
        };
    }
}

public sealed class SloRecommendation
{
    public required string ScenarioId { get; init; }
    public required string TenantId { get; init; }
    public required string Report { get; init; }
    public required DateTimeOffset GeneratedAt { get; init; }
}
