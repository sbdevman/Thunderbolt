using Microsoft.Extensions.Logging;
using Microsoft.SemanticKernel;
using Microsoft.SemanticKernel.Agents;
using Microsoft.SemanticKernel.Agents.Chat;
using Microsoft.SemanticKernel.ChatCompletion;
using Thunderbolt.Agents.Configuration;

namespace Thunderbolt.Agents.Agents;

/// <summary>
/// Multi-agent test planner that uses Semantic Kernel AgentGroupChat to orchestrate
/// a conversation between specialized agents: Planner, ScenarioWriter, and Reviewer.
/// </summary>
public sealed class TestPlannerAgent
{
    private readonly Kernel _kernel;
    private readonly AiOptions _options;
    private readonly ILogger<TestPlannerAgent> _logger;

    public TestPlannerAgent(Kernel kernel, AiOptions options, ILogger<TestPlannerAgent> logger)
    {
        _kernel = kernel;
        _options = options;
        _logger = logger;
    }

    public async Task<TestPlanResult> PlanAsync(
        string systemDescription,
        string tenantId,
        CancellationToken ct = default)
    {
        _logger.LogInformation("TestPlannerAgent starting multi-agent planning for tenant {TenantId}", tenantId);

        // Check if AI chat completion service is available
        var chatService = _kernel.GetAllServices<IChatCompletionService>().FirstOrDefault();
        if (chatService is null)
        {
            _logger.LogWarning("AI chat completion service is not configured. Cannot plan tests");
            return new TestPlanResult
            {
                TenantId = tenantId,
                Conversation = ["AI service is not configured. Please configure the AI provider " +
                               "(Thunderbolt:Ai section in appsettings) with a valid Endpoint and ApiKey."],
                FinalReport = "AI service is not configured.",
                GeneratedAt = DateTimeOffset.UtcNow
            };
        }

        var planner = new ChatCompletionAgent
        {
            Name = "Planner",
            Instructions = """
                You are a test planning architect. Given a system description, you:
                1. Identify all endpoints/services that should be load tested.
                2. Determine traffic ratios (which endpoints get more traffic).
                3. Identify edge cases: authentication flows, rate limits, large payloads, WebSocket connections.
                4. Propose a test plan with 3-5 scenarios covering: baseline, stress, spike, and soak testing.
                5. For each scenario, specify: target endpoints, VU counts, duration, and what to measure.

                Output a structured test plan as a numbered list of scenarios with details.
                When you're satisfied with the plan, say PLAN_COMPLETE.
                """,
            Kernel = _kernel,
            Arguments = new KernelArguments(
                new PromptExecutionSettings
                {
                    FunctionChoiceBehavior = FunctionChoiceBehavior.Auto()
                })
        };

        var writer = new ChatCompletionAgent
        {
            Name = "ScenarioWriter",
            Instructions = """
                You are a scenario implementation specialist. When the Planner proposes test scenarios:
                1. Call get_scenario_schema to learn the valid JSON format.
                2. Convert each planned scenario into a valid Thunderbolt scenario JSON definition.
                3. Call validate_scenario_json for each scenario to verify correctness.
                4. Include realistic think times, proper assertions, and appropriate load profiles.
                5. Present all generated scenarios.

                When all scenarios are generated and validated, say SCENARIOS_COMPLETE.
                """,
            Kernel = _kernel,
            Arguments = new KernelArguments(
                new PromptExecutionSettings
                {
                    FunctionChoiceBehavior = FunctionChoiceBehavior.Auto()
                })
        };

        var reviewer = new ChatCompletionAgent
        {
            Name = "Reviewer",
            Instructions = """
                You are a QA/performance testing reviewer. Review the generated scenarios for:
                1. Completeness — Are all critical endpoints covered?
                2. Realism — Are VU counts, durations, and think times realistic?
                3. Assertions — Does each scenario have meaningful pass/fail criteria?
                4. Edge cases — Are auth, errors, timeouts, and large payloads considered?
                5. Load profiles — Is there a good mix of ramp-up, constant, spike patterns?

                If you find issues, describe them clearly so ScenarioWriter can fix them.
                When everything looks good, say APPROVED and provide a final summary.
                """,
            Kernel = _kernel,
            Arguments = new KernelArguments(
                new PromptExecutionSettings
                {
                    FunctionChoiceBehavior = FunctionChoiceBehavior.Auto()
                })
        };

        var groupChat = new AgentGroupChat(planner, writer, reviewer)
        {
            ExecutionSettings = new AgentGroupChatSettings
            {
                TerminationStrategy = new ApprovalTerminationStrategy
                {
                    Agents = [reviewer],
                    MaximumIterations = 12
                },
                SelectionStrategy = new SequentialSelectionStrategy()
            }
        };

        groupChat.AddChatMessage(new ChatMessageContent(
            AuthorRole.User,
            $"System to test:\n\n{systemDescription}\n\nTenant: {tenantId}\n\n" +
            "Please create a comprehensive load test plan with scenario definitions."));

        var conversation = new List<string>();
        await foreach (var message in groupChat.InvokeAsync(ct))
        {
            conversation.Add($"**{message.AuthorName}**: {message.Content}");
        }

        _logger.LogInformation("TestPlannerAgent completed with {MessageCount} messages", conversation.Count);

        return new TestPlanResult
        {
            TenantId = tenantId,
            Conversation = conversation,
            FinalReport = conversation.Count > 0 ? conversation[^1] : "No output produced.",
            GeneratedAt = DateTimeOffset.UtcNow
        };
    }
}

/// <summary>
/// Terminates the group chat when the Reviewer agent says "APPROVED".
/// </summary>
internal sealed class ApprovalTerminationStrategy : TerminationStrategy
{
    protected override Task<bool> ShouldAgentTerminateAsync(
        Agent agent,
        IReadOnlyList<ChatMessageContent> history,
        CancellationToken cancellationToken = default)
    {
        var lastMessage = history[^1].Content ?? string.Empty;
        return Task.FromResult(
            lastMessage.Contains("APPROVED", StringComparison.OrdinalIgnoreCase));
    }
}

public sealed class TestPlanResult
{
    public required string TenantId { get; init; }
    public required IReadOnlyList<string> Conversation { get; init; }
    public required string FinalReport { get; init; }
    public required DateTimeOffset GeneratedAt { get; init; }
}

/// <summary>
/// Selects agents in sequential round-robin order: Planner → Writer → Reviewer → Planner → ...
/// </summary>
internal sealed class SequentialSelectionStrategy : SelectionStrategy
{
    private int _index;

    protected override Task<Agent> SelectAgentAsync(
        IReadOnlyList<Agent> agents,
        IReadOnlyList<ChatMessageContent> history,
        CancellationToken cancellationToken = default)
    {
        var agent = agents[_index % agents.Count];
        _index++;
        return Task.FromResult(agent);
    }
}

