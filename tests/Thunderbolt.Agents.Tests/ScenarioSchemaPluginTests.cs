using FluentAssertions;
using Thunderbolt.Agents.Plugins;

namespace Thunderbolt.Agents.Tests;

/// <summary>
/// Tests for the ScenarioSchemaPlugin — validates that the plugin provides correct
/// schema information and validates scenarios properly.
/// </summary>
public sealed class ScenarioSchemaPluginTests
{
    private readonly ScenarioSchemaPlugin _plugin = new();

    [Fact]
    public void GetScenarioSchema_ReturnsNonEmptySchemaWithRequiredFields()
    {
        var schema = _plugin.GetScenarioSchema();

        schema.Should().NotBeNullOrWhiteSpace();
        schema.Should().Contain("name");
        schema.Should().Contain("loadProfile");
        schema.Should().Contain("steps");
        schema.Should().Contain("assertions");
        schema.Should().Contain("rampup");
        schema.Should().Contain("constant");
        schema.Should().Contain("spike");
        schema.Should().Contain("http");
        schema.Should().Contain("grpc");
    }

    [Fact]
    public void GetLoadProfileExamples_ReturnsValidJsonWithAllProfileTypes()
    {
        var examples = _plugin.GetLoadProfileExamples();

        examples.Should().NotBeNullOrWhiteSpace();
        examples.Should().Contain("rampup");
        examples.Should().Contain("constant");
        examples.Should().Contain("steps");
        examples.Should().Contain("spike");
    }

    [Fact]
    public void ValidateScenarioJson_WithValidScenario_ReturnsValid()
    {
        var json = """
        {
            "name": "API Stress Test",
            "description": "Stress test the orders endpoint",
            "protocol": "http",
            "loadProfile": {
                "type": "rampup",
                "fromUsers": 0,
                "toUsers": 500,
                "durationSeconds": 300
            },
            "steps": [
                {
                    "name": "Get Orders",
                    "type": "http_request",
                    "method": "GET",
                    "url": "https://api.example.com/api/orders",
                    "thinkTimeMs": 200
                }
            ],
            "assertions": [
                {
                    "type": "response_time_percentile",
                    "percentile": 95,
                    "maxMs": 300
                },
                {
                    "type": "error_rate",
                    "maxErrorRate": 0.01
                }
            ]
        }
        """;

        var result = _plugin.ValidateScenarioJson(json);

        result.Should().Contain("Valid");
    }

    [Fact]
    public void ValidateScenarioJson_WithMissingName_ReportsIssue()
    {
        var json = """
        {
            "name": "",
            "loadProfile": { "type": "constant", "users": 10, "durationSeconds": 60 },
            "steps": [
                { "name": "Step1", "url": "https://example.com" }
            ]
        }
        """;

        var result = _plugin.ValidateScenarioJson(json);

        result.Should().Contain("Missing 'name'");
    }

    [Fact]
    public void ValidateScenarioJson_WithNoSteps_ReportsIssue()
    {
        var json = """
        {
            "name": "Test",
            "loadProfile": { "type": "constant" },
            "steps": []
        }
        """;

        var result = _plugin.ValidateScenarioJson(json);

        result.Should().Contain("At least one step is required");
    }

    [Fact]
    public void ValidateScenarioJson_WithInvalidJson_ReportsError()
    {
        var result = _plugin.ValidateScenarioJson("{ invalid json }}}");

        result.Should().Contain("Invalid JSON");
    }

    [Fact]
    public void ValidateScenarioJson_WithMissingUrl_ReportsIssue()
    {
        var json = """
        {
            "name": "Test",
            "loadProfile": { "type": "constant", "users": 10, "durationSeconds": 60 },
            "steps": [
                { "name": "Step1", "url": "" }
            ]
        }
        """;

        var result = _plugin.ValidateScenarioJson(json);

        result.Should().Contain("missing a URL");
    }
}

