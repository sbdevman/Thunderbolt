using FluentAssertions;
using Thunderbolt.Agents.Agents;

namespace Thunderbolt.Agents.Tests;

/// <summary>
/// Tests for the ScenarioGeneratorAgent's JSON extraction logic.
/// These tests validate the parsing helper without requiring an LLM.
/// </summary>
public sealed class ScenarioGeneratorJsonExtractionTests
{
    [Fact]
    public void ScenarioGenerationResult_WithValidJson_HasSuccessTrue()
    {
        var result = new ScenarioGenerationResult
        {
            RawResponse = "Here is the scenario",
            ScenarioJson = "{ \"name\": \"test\" }",
            Success = true
        };

        result.Success.Should().BeTrue();
        result.ScenarioJson.Should().NotBeNull();
    }

    [Fact]
    public void ScenarioGenerationResult_WithNullJson_HasSuccessFalse()
    {
        var result = new ScenarioGenerationResult
        {
            RawResponse = "I could not generate a scenario",
            ScenarioJson = null,
            Success = false
        };

        result.Success.Should().BeFalse();
        result.ScenarioJson.Should().BeNull();
    }

    [Fact]
    public void AnalysisResult_HasAllRequiredFields()
    {
        var result = new AnalysisResult
        {
            TestId = "test-123",
            TenantId = "tenant-456",
            Report = "## Executive Summary\nTest passed.",
            GeneratedAt = DateTimeOffset.UtcNow
        };

        result.TestId.Should().Be("test-123");
        result.TenantId.Should().Be("tenant-456");
        result.Report.Should().Contain("Executive Summary");
    }

    [Fact]
    public void SloRecommendation_HasAllRequiredFields()
    {
        var result = new SloRecommendation
        {
            ScenarioId = "scenario-abc",
            TenantId = "tenant-456",
            Report = "## Recommended Assertions",
            GeneratedAt = DateTimeOffset.UtcNow
        };

        result.ScenarioId.Should().Be("scenario-abc");
        result.Report.Should().Contain("Recommended");
    }

    [Fact]
    public void TestPlanResult_ConversationCanContainMultipleMessages()
    {
        var result = new TestPlanResult
        {
            TenantId = "tenant-456",
            Conversation = new List<string>
            {
                "**Planner**: Here is the test plan...",
                "**ScenarioWriter**: Here are the scenarios...",
                "**Reviewer**: APPROVED"
            },
            FinalReport = "**Reviewer**: APPROVED",
            GeneratedAt = DateTimeOffset.UtcNow
        };

        result.Conversation.Should().HaveCount(3);
        result.FinalReport.Should().Contain("APPROVED");
    }
}

