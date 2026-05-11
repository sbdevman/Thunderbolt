using Marten;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel;
using Thunderbolt.Agents.Agents;
using Thunderbolt.Agents.Configuration;
using Thunderbolt.Agents.Plugins;
using Thunderbolt.Metrics.Queries;

namespace Thunderbolt.Agents.Extensions;

/// <summary>
/// Extension methods to register Thunderbolt AI agent services into the DI container.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Adds Thunderbolt AI agent services (Semantic Kernel, plugins, and agents) to the service collection.
    /// </summary>
    public static IServiceCollection AddThunderboltAgents(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        var aiOptions = configuration.GetSection(AiOptions.SectionName).Get<AiOptions>() ?? new AiOptions();
        services.AddSingleton(aiOptions);

        // Register the Semantic Kernel with the configured AI provider
        services.AddSingleton<Kernel>(sp =>
        {
            var logger = sp.GetRequiredService<ILoggerFactory>().CreateLogger("Thunderbolt.Agents");
            var builder = Kernel.CreateBuilder();

            // Build a custom HttpClient that bypasses SSL validation when configured
            HttpClient? customHttpClient = null;
            if (aiOptions.SkipSslValidation)
            {
                logger.LogWarning(
                    "AI provider SSL certificate validation is DISABLED (Thunderbolt:Ai:SkipSslValidation=true). " +
                    "Do NOT use this setting in production!");
                var handler = new HttpClientHandler
                {
                    ServerCertificateCustomValidationCallback =
                        HttpClientHandler.DangerousAcceptAnyServerCertificateValidator
                };
                customHttpClient = new HttpClient(handler);
            }

            // Add AI chat completion service based on provider
            var aiConfigured = false;
            switch (aiOptions.Provider.ToLowerInvariant())
            {
                case "azureopenai":
                    if (string.IsNullOrWhiteSpace(aiOptions.Endpoint) || string.IsNullOrWhiteSpace(aiOptions.ApiKey))
                    {
                        logger.LogWarning(
                            "AzureOpenAI is not fully configured (Endpoint or ApiKey missing). " +
                            "AI agents will be unavailable. Configure Thunderbolt:Ai:Endpoint and Thunderbolt:Ai:ApiKey to enable AI features");
                    }
                    else
                    {
                        builder.AddAzureOpenAIChatCompletion(
                            deploymentName: aiOptions.ModelId,
                            endpoint: aiOptions.Endpoint,
                            apiKey: aiOptions.ApiKey,
                            httpClient: customHttpClient);
                        aiConfigured = true;
                    }
                    break;

                case "openai":
                    if (string.IsNullOrWhiteSpace(aiOptions.ApiKey))
                    {
                        logger.LogWarning(
                            "OpenAI is not fully configured (ApiKey missing). " +
                            "AI agents will be unavailable. Configure Thunderbolt:Ai:ApiKey to enable AI features");
                    }
                    else
                    {
                        builder.AddOpenAIChatCompletion(
                            modelId: aiOptions.ModelId,
                            apiKey: aiOptions.ApiKey,
                            httpClient: customHttpClient);
                        aiConfigured = true;
                    }
                    break;

                default:
                    logger.LogWarning(
                        "Unknown AI provider: {Provider}. Supported: AzureOpenAI, OpenAI. AI agents will be unavailable",
                        aiOptions.Provider);
                    break;
            }

            if (!aiConfigured)
            {
                logger.LogWarning("AI chat completion service is NOT registered. AI agent endpoints will return errors");
            }

            // Register plugins
            builder.Plugins.AddFromObject(new ScenarioSchemaPlugin(), "ScenarioSchema");

            var store = sp.GetRequiredService<IDocumentStore>();
            builder.Plugins.AddFromObject(new TestHistoryPlugin(store), "TestHistory");

            var metricsQuery = sp.GetRequiredService<InfluxMetricsQueryService>();
            builder.Plugins.AddFromObject(new MetricsPlugin(metricsQuery), "Metrics");

            // Add logging
            builder.Services.AddSingleton(sp.GetRequiredService<ILoggerFactory>());

            return builder.Build();
        });

        // Register agent services
        if (aiOptions.Agents.ScenarioGenerator)
        {
            services.AddSingleton<ScenarioGeneratorAgent>(sp => new ScenarioGeneratorAgent(
                sp.GetRequiredService<Kernel>(),
                sp.GetRequiredService<AiOptions>(),
                sp.GetRequiredService<ILogger<ScenarioGeneratorAgent>>()));
        }

        if (aiOptions.Agents.MetricsAnalyst)
        {
            services.AddSingleton<MetricsAnalystAgent>(sp => new MetricsAnalystAgent(
                sp.GetRequiredService<Kernel>(),
                sp.GetRequiredService<AiOptions>(),
                sp.GetRequiredService<ILogger<MetricsAnalystAgent>>()));
        }

        if (aiOptions.Agents.SloAdvisor)
        {
            services.AddSingleton<SloAdvisorAgent>(sp => new SloAdvisorAgent(
                sp.GetRequiredService<Kernel>(),
                sp.GetRequiredService<AiOptions>(),
                sp.GetRequiredService<ILogger<SloAdvisorAgent>>()));
        }

        if (aiOptions.Agents.TestPlanner)
        {
            services.AddSingleton<TestPlannerAgent>(sp => new TestPlannerAgent(
                sp.GetRequiredService<Kernel>(),
                sp.GetRequiredService<AiOptions>(),
                sp.GetRequiredService<ILogger<TestPlannerAgent>>()));
        }

        if (aiOptions.Agents.TestComparison)
        {
            services.AddSingleton<TestComparisonAgent>(sp => new TestComparisonAgent(
                sp.GetRequiredService<Kernel>(),
                sp.GetRequiredService<AiOptions>(),
                sp.GetRequiredService<IDocumentStore>(),
                sp.GetRequiredService<InfluxMetricsQueryService>(),
                sp.GetRequiredService<ILogger<TestComparisonAgent>>()));
        }

        return services;
    }
}

