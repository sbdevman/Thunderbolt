namespace Thunderbolt.Agents.Configuration;

/// <summary>
/// Configuration for AI agent services.
/// Supports Azure OpenAI, OpenAI, and local Ollama endpoints.
/// </summary>
public sealed class AiOptions
{
    public const string SectionName = "Thunderbolt:Ai";

    /// <summary>
    /// Provider type: "AzureOpenAI", "OpenAI", or "Ollama".
    /// </summary>
    public string Provider { get; set; } = "AzureOpenAI";

    /// <summary>
    /// Azure OpenAI deployment name or OpenAI model name (e.g., "gpt-4o").
    /// </summary>
    public string ModelId { get; set; } = "gpt-4o";

    /// <summary>
    /// Azure OpenAI endpoint URL (required for AzureOpenAI provider).
    /// </summary>
    public string? Endpoint { get; set; }

    /// <summary>
    /// API key for Azure OpenAI or OpenAI.
    /// </summary>
    public string? ApiKey { get; set; }

    /// <summary>
    /// Maximum tokens per agent invocation to cap costs.
    /// </summary>
    public int MaxTokens { get; set; } = 4096;

    /// <summary>
    /// Default temperature for agent completions.
    /// </summary>
    public double Temperature { get; set; } = 0.3;

    /// <summary>
    /// Skip SSL certificate validation when connecting to the AI provider endpoint.
    /// ⚠️ Only use in development / behind corporate proxies – never in production.
    /// </summary>
    public bool SkipSslValidation { get; set; }

    /// <summary>
    /// Enable/disable individual agents.
    /// </summary>
    public AgentToggle Agents { get; set; } = new();
}

public sealed class AgentToggle
{
    public bool ScenarioGenerator { get; set; } = true;
    public bool MetricsAnalyst { get; set; } = true;
    public bool SloAdvisor { get; set; } = true;
    public bool TestPlanner { get; set; } = true;
    public bool TestComparison { get; set; } = true;
}

