using FluentAssertions;
using Thunderbolt.Agents.Configuration;

namespace Thunderbolt.Agents.Tests;

/// <summary>
/// Tests for AI configuration options and defaults.
/// </summary>
public sealed class AiOptionsTests
{
    [Fact]
    public void DefaultOptions_HaveExpectedDefaults()
    {
        var options = new AiOptions();

        options.Provider.Should().Be("AzureOpenAI");
        options.ModelId.Should().Be("gpt-4o");
        options.MaxTokens.Should().Be(4096);
        options.Temperature.Should().Be(0.3);
        options.SkipSslValidation.Should().BeFalse();
    }

    [Fact]
    public void DefaultAgentToggles_AreAllEnabled()
    {
        var toggles = new AgentToggle();

        toggles.ScenarioGenerator.Should().BeTrue();
        toggles.MetricsAnalyst.Should().BeTrue();
        toggles.SloAdvisor.Should().BeTrue();
        toggles.TestPlanner.Should().BeTrue();
    }

    [Fact]
    public void SectionName_IsCorrect()
    {
        AiOptions.SectionName.Should().Be("Thunderbolt:Ai");
    }
}

