using FluentAssertions;
using Thunderbolt.Scenarios.Parsing;

namespace Thunderbolt.Scenarios.Tests;

/// <summary>
/// Validates that ExtractorDefinition is correctly deserialized from JSON scenario definitions.
/// </summary>
public sealed class ExtractorParsingTests
{
    private readonly ScenarioParser _parser = new();

    [Fact]
    public void ParseJsonStepWithRegexExtractorDeserializesCorrectly()
    {
        var json = """
        {
            "name": "Test Scenario",
            "protocol": "http",
            "loadProfile": { "type": "constant", "users": 1, "durationSeconds": 10 },
            "steps": [
                {
                    "name": "Homepage",
                    "method": "GET",
                    "url": "https://example.com",
                    "extractors": [
                        {
                            "type": "regex",
                            "name": "csrfToken",
                            "pattern": "<meta name=\"csrf\" content=\"([^\"]+)\""
                        }
                    ]
                }
            ]
        }
        """;

        var result = _parser.ParseJson(json);

        result.Steps.Should().HaveCount(1);
        result.Steps[0].Extractors.Should().HaveCount(1);

        var extractor = result.Steps[0].Extractors[0];
        extractor.Type.Should().Be("regex");
        extractor.Name.Should().Be("csrfToken");
        extractor.Pattern.Should().Contain("csrf");
        extractor.DefaultValue.Should().BeNull();
        extractor.Source.Should().Be("body"); // default
    }

    [Fact]
    public void ParseJsonStepWithMultipleExtractorTypesDeserializesAll()
    {
        var json = """
        {
            "name": "Multi-Extractor Scenario",
            "protocol": "http",
            "loadProfile": { "type": "constant", "users": 1, "durationSeconds": 10 },
            "steps": [
                {
                    "name": "API Call",
                    "method": "POST",
                    "url": "https://example.com/api",
                    "extractors": [
                        {
                            "type": "json_path",
                            "name": "cartId",
                            "pattern": "data.cartId",
                            "defaultValue": ""
                        },
                        {
                            "type": "header",
                            "name": "location",
                            "pattern": "Location"
                        },
                        {
                            "type": "cookie",
                            "name": "sessionId",
                            "pattern": "JSESSIONID",
                            "defaultValue": "none"
                        },
                        {
                            "type": "regex",
                            "name": "token",
                            "pattern": "token=([a-f0-9]+)",
                            "source": "body"
                        }
                    ]
                }
            ]
        }
        """;

        var result = _parser.ParseJson(json);
        var extractors = result.Steps[0].Extractors;

        extractors.Should().HaveCount(4);

        extractors[0].Type.Should().Be("json_path");
        extractors[0].Name.Should().Be("cartId");
        extractors[0].Pattern.Should().Be("data.cartId");
        extractors[0].DefaultValue.Should().Be("");

        extractors[1].Type.Should().Be("header");
        extractors[1].Name.Should().Be("location");
        extractors[1].Pattern.Should().Be("Location");
        extractors[1].DefaultValue.Should().BeNull();

        extractors[2].Type.Should().Be("cookie");
        extractors[2].Name.Should().Be("sessionId");
        extractors[2].Pattern.Should().Be("JSESSIONID");
        extractors[2].DefaultValue.Should().Be("none");

        extractors[3].Type.Should().Be("regex");
        extractors[3].Source.Should().Be("body");
    }

    [Fact]
    public void ParseJsonStepWithNoExtractorsDefaultsToEmptyList()
    {
        var json = """
        {
            "name": "No Extractors",
            "protocol": "http",
            "loadProfile": { "type": "constant", "users": 1, "durationSeconds": 10 },
            "steps": [
                {
                    "name": "Simple Step",
                    "method": "GET",
                    "url": "https://example.com"
                }
            ]
        }
        """;

        var result = _parser.ParseJson(json);

        result.Steps[0].Extractors.Should().NotBeNull();
        result.Steps[0].Extractors.Should().BeEmpty();
    }

    [Fact]
    public void ParseJsonEcommerceScenarioFileAllStepsHaveExtractors()
    {
        var scenarioPath = Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..", "..", "scenarios", "ecommerce-example.json");

        if (!File.Exists(scenarioPath))
            return; // skip if not running from repo root

        var json = File.ReadAllText(scenarioPath);
        var result = _parser.ParseJson(json);

        result.Steps.Should().HaveCountGreaterThan(0);
        foreach (var step in result.Steps)
        {
            step.Extractors.Should().NotBeNull(
                $"step '{step.Name}' should have an extractors list");
            step.Extractors.Should().HaveCountGreaterThan(0,
                $"step '{step.Name}' should have at least one extractor");
        }
    }
}
