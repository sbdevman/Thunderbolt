using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.Agents;
using Microsoft.SemanticKernel.ChatCompletion;
using Thunderbolt.Agents.Configuration;
using Thunderbolt.Agents.Plugins;

namespace Thunderbolt.Agents.Agents;

/// <summary>
/// AI agent that generates Thunderbolt load test scenario definitions from natural language descriptions.
/// Uses Semantic Kernel function calling to validate output against the real ScenarioParser.
/// </summary>
public sealed class ScenarioGeneratorAgent
{
    private readonly Kernel _kernel;
    private readonly AiOptions _options;
    private readonly ILogger<ScenarioGeneratorAgent> _logger;

    private const string SystemPrompt = """
        You are a performance engineering expert that generates load test scenario definitions
        for the Thunderbolt distributed load testing platform.

        Your job:
        1. Parse the user's natural language request to understand their testing goals.
        2. Call get_scenario_schema to learn the valid schema.
        3. Generate a complete, valid JSON scenario definition.
        4. Call validate_scenario_json to verify your output parses correctly.
        5. If validation fails, fix the issues and re-validate.

        Guidelines:
        - Always include realistic think times (100-500ms) between steps to simulate real users.
        - Default to HTTP protocol unless the user specifies otherwise.
        - Include at least one assertion (P95 latency or error rate) unless told not to.
        - Use sensible defaults: 30s timeout, 60s duration if not specified.
        - For ramp-up tests, start from 0 users unless specified.
        - When the user mentions "stress test", use higher VU counts and ramp-up profiles.
        - When the user mentions "soak test", use constant profile with longer durations.
        - When the user mentions "spike test", use the spike profile type.

        Return ONLY the final validated JSON scenario definition in your response, wrapped in a
        ```json code block. Do not include explanatory text outside the code block unless the
        user's request is ambiguous and you need clarification.
        """;

    public ScenarioGeneratorAgent(Kernel kernel, AiOptions options, ILogger<ScenarioGeneratorAgent> logger)
    {
        _kernel = kernel;
        _options = options;
        _logger = logger;
    }

    public async Task<ScenarioGenerationResult> GenerateAsync(
        string userPrompt,
        CancellationToken ct = default)
    {
        _logger.LogInformation("ScenarioGeneratorAgent invoked with prompt: {Prompt}", userPrompt);

        // Check if AI chat completion service is available
        var chatService = _kernel.GetAllServices<IChatCompletionService>().FirstOrDefault();
        if (chatService is null)
        {
            _logger.LogWarning("AI chat completion service is not configured. Cannot generate scenario");
            return new ScenarioGenerationResult
            {
                RawResponse = "AI service is not configured. Please configure the AI provider " +
                              "(Thunderbolt:Ai section in appsettings) with a valid Endpoint and ApiKey to enable scenario generation.",
                ScenarioJson = null,
                Success = false
            };
        }

        var agent = new ChatCompletionAgent
        {
            Name = "ScenarioGenerator",
            Instructions = SystemPrompt,
            Kernel = _kernel,
            Arguments = new KernelArguments(
                new PromptExecutionSettings
                {
                    FunctionChoiceBehavior = FunctionChoiceBehavior.Auto()
                })
        };

        var history = new ChatHistory();
        history.AddUserMessage(userPrompt);

        var response = string.Empty;
        await foreach (var chunk in agent.InvokeAsync(history, cancellationToken: ct))
        {
            response += chunk.Message.Content;
        }

        // Extract JSON from response (handle ```json blocks)
        var json = ExtractJson(response);

        _logger.LogInformation("ScenarioGeneratorAgent produced scenario ({Length} chars)", json?.Length ?? 0);

        return new ScenarioGenerationResult
        {
            RawResponse = response,
            ScenarioJson = json,
            Success = json is not null
        };
    }

    private static string? ExtractJson(string response)
    {
        // Try to extract from ```json ... ``` code block
        var jsonStart = response.IndexOf("```json", StringComparison.OrdinalIgnoreCase);
        if (jsonStart >= 0)
        {
            jsonStart = response.IndexOf('\n', jsonStart) + 1;
            var jsonEnd = response.IndexOf("```", jsonStart, StringComparison.Ordinal);
            if (jsonEnd > jsonStart)
            {
                return response[jsonStart..jsonEnd].Trim();
            }
        }

        // Try raw JSON (starts with {)
        var braceStart = response.IndexOf('{');
        var braceEnd = response.LastIndexOf('}');
        if (braceStart >= 0 && braceEnd > braceStart)
        {
            return response[braceStart..(braceEnd + 1)].Trim();
        }

        return null;
    }
}

public sealed class ScenarioGenerationResult
{
    public required string RawResponse { get; init; }
    public string? ScenarioJson { get; init; }
    public bool Success { get; init; }
}

