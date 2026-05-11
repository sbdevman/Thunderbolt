using FluentAssertions;
using Thunderbolt.Agents.Agents;

namespace Thunderbolt.Agents.Tests;

/// <summary>
/// Tests for ScenarioGeneratorAgent.ExtractJson private method via reflection,
/// and ScenarioGenerationResult construction.
/// </summary>
public sealed class ScenarioGeneratorExtractJsonTests
{
    private static string? ExtractJson(string response)
    {
        // Use reflection to test private static method
        var method = typeof(ScenarioGeneratorAgent)
            .GetMethod("ExtractJson", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
        return (string?)method?.Invoke(null, new object[] { response });
    }

    [Fact]
    public void ExtractJson_WithJsonCodeBlock_ExtractsContent()
    {
        var response = """
            Here is your scenario:
            ```json
            {"name": "test"}
            ```
            Done!
            """;

        var result = ExtractJson(response);
        result.Should().Contain("\"name\": \"test\"");
    }

    [Fact]
    public void ExtractJson_WithRawJson_ExtractsContent()
    {
        var response = "Some text {\"name\": \"test\"} more text";
        var result = ExtractJson(response);
        result.Should().Contain("\"name\": \"test\"");
    }

    [Fact]
    public void ExtractJson_NoJson_ReturnsNull()
    {
        var result = ExtractJson("No JSON here at all");
        result.Should().BeNull();
    }

    [Fact]
    public void ExtractJson_EmptyCodeBlock_ReturnsNull()
    {
        var response = "```json\n```";
        // jsonStart after \n would equal jsonEnd, trim would be empty, but it gets extracted
        var result = ExtractJson(response);
        // Either null or empty string
        result.Should().BeNullOrEmpty();
    }

    [Fact]
    public void ExtractJson_CaseInsensitiveJsonBlock()
    {
        var response = "```JSON\n{\"x\":1}\n```";
        var result = ExtractJson(response);
        result.Should().Contain("\"x\":1");
    }
}

