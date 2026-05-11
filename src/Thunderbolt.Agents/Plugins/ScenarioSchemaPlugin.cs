using System.ComponentModel;
using System.Text.Json;
using Microsoft.SemanticKernel;
using Thunderbolt.Scenarios.Parsing;

namespace Thunderbolt.Agents.Plugins;

/// <summary>
/// Semantic Kernel plugin that provides scenario schema knowledge to AI agents.
/// Agents use this to understand the valid schema and validate generated scenarios.
/// </summary>
public sealed class ScenarioSchemaPlugin
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    [KernelFunction("get_scenario_schema")]
    [Description("Returns the complete JSON schema reference for a Thunderbolt load test scenario definition. Use this to understand the valid structure before generating a scenario.")]
    public string GetScenarioSchema()
    {
        return """
        {
          "description": "Thunderbolt Load Test Scenario Definition",
          "schema": {
            "name": "string (required) — Human-readable scenario name",
            "description": "string — Scenario description",
            "protocol": "string — Protocol type: http, grpc, websocket, mqtt, amqp, rawtcp, rawudp",
            "loadProfile": {
              "type": "string (required) — One of: rampup, constant, steps, spike",
              "users": "int — Target concurrent virtual users (for constant/spike)",
              "fromUsers": "int — Starting VU count (for rampup)",
              "toUsers": "int — Ending VU count (for rampup)",
              "peakUsers": "int — Peak VU count during spikes (for spike)",
              "durationSeconds": "double — Total test duration in seconds",
              "spikeIntervalSeconds": "double — Interval between spikes (for spike)",
              "spikeDurationSeconds": "double — Duration of each spike (for spike)",
              "stages": [
                {
                  "users": "int — VU count for this stage",
                  "durationSeconds": "double — Duration of this stage in seconds"
                }
              ]
            },
            "steps": [
              {
                "name": "string (required) — Step name",
                "type": "string — Step type: http_request, grpc_call, ws_send, mqtt_publish",
                "method": "string — HTTP method: GET, POST, PUT, DELETE, PATCH",
                "url": "string (required) — Target URL or endpoint",
                "headers": { "key": "value" },
                "body": "string — Request body (JSON string)",
                "contentType": "string — e.g. application/json",
                "thinkTimeMs": "double — Pause after this step in milliseconds",
                "timeoutSeconds": "double — Step timeout",
                "properties": { "key": "value — Protocol-specific properties" }
              }
            ],
            "assertions": [
              {
                "type": "string — Assertion type: response_time_percentile, error_rate, throughput",
                "percentile": "double — Which percentile (50, 75, 90, 95, 99)",
                "maxMs": "double — Maximum allowed latency in ms",
                "maxErrorRate": "double — Maximum error rate as decimal (e.g. 0.01 = 1%)",
                "minRps": "double — Minimum requests per second"
              }
            ],
            "variables": { "key": "value — Reusable variables for step templates" },
            "dataFeeder": {
              "type": "string — csv or json",
              "filePath": "string — Path to CSV file",
              "strategy": "string — round_robin, random, unique",
              "data": [ { "key": "value" } ]
            }
          }
        }
        """;
    }

    [KernelFunction("validate_scenario_json")]
    [Description("Validates whether a scenario definition JSON string can be parsed successfully. Returns 'Valid' or an error message.")]
    public string ValidateScenarioJson(
        [Description("The scenario definition JSON to validate")] string scenarioJson)
    {
        try
        {
            var parser = new ScenarioParser();
            var definition = parser.ParseJson(scenarioJson);

            var issues = new List<string>();
            if (string.IsNullOrWhiteSpace(definition.Name))
                issues.Add("Missing 'name' field");
            if (definition.Steps.Count == 0)
                issues.Add("At least one step is required");
            if (string.IsNullOrWhiteSpace(definition.LoadProfile.Type))
                issues.Add("Missing 'loadProfile.type' field");

            foreach (var step in definition.Steps)
            {
                if (string.IsNullOrWhiteSpace(step.Url))
                    issues.Add($"Step '{step.Name}' is missing a URL");
            }

            return issues.Count == 0
                ? "Valid — scenario parsed successfully."
                : $"Validation issues: {string.Join("; ", issues)}";
        }
        catch (Exception ex)
        {
            return $"Invalid JSON: {ex.Message}";
        }
    }

    [KernelFunction("get_load_profile_examples")]
    [Description("Returns example load profile configurations for common testing patterns.")]
    public string GetLoadProfileExamples()
    {
        var examples = new
        {
            rampUp = new { type = "rampup", fromUsers = 0, toUsers = 500, durationSeconds = 300 },
            constant = new { type = "constant", users = 200, durationSeconds = 600 },
            stepped = new
            {
                type = "steps",
                stages = new[]
                {
                    new { users = 50, durationSeconds = 60.0 },
                    new { users = 200, durationSeconds = 120.0 },
                    new { users = 500, durationSeconds = 120.0 },
                    new { users = 50, durationSeconds = 60.0 }
                }
            },
            spike = new
            {
                type = "spike",
                users = 50,
                peakUsers = 500,
                spikeIntervalSeconds = 60,
                spikeDurationSeconds = 10,
                durationSeconds = 300
            }
        };

        return JsonSerializer.Serialize(examples, JsonOptions);
    }
}

