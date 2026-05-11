using System.Text.Json;
using Thunderbolt.Core.Models;
using Thunderbolt.Core.Scenarios;
using Thunderbolt.Scenarios.Profiles;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

namespace Thunderbolt.Scenarios.Parsing;

/// <summary>
/// Parses YAML or JSON scenario definitions into IScenario instances.
/// </summary>
public sealed class ScenarioParser
{
    private readonly IDeserializer _yamlDeserializer;
    private readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    public ScenarioParser()
    {
        _yamlDeserializer = new DeserializerBuilder()
            .WithNamingConvention(CamelCaseNamingConvention.Instance)
            .Build();
    }

    public ScenarioDefinition ParseYaml(string yaml)
    {
        return _yamlDeserializer.Deserialize<ScenarioDefinition>(yaml);
    }

    public ScenarioDefinition ParseJson(string json)
    {
        return JsonSerializer.Deserialize<ScenarioDefinition>(json, _jsonOptions)
            ?? throw new InvalidOperationException("Failed to parse JSON scenario definition");
    }

    public static ILoadProfile BuildLoadProfile(LoadProfileDefinition def)
    {
        return def.Type.ToLowerInvariant() switch
        {
            "rampup" or "ramp_up" or "ramp-up" => new RampUpProfile(
                def.FromUsers ?? 0,
                def.ToUsers ?? def.Users ?? 100,
                TimeSpan.FromSeconds(def.DurationSeconds ?? 60)),

            "constant" => new ConstantProfile(
                def.Users ?? 100,
                TimeSpan.FromSeconds(def.DurationSeconds ?? 60)),

            "steps" or "stepped" => new SteppedProfile(
                (def.Stages ?? []).Select(s =>
                    (s.Users, TimeSpan.FromSeconds(s.DurationSeconds))).ToList()),

            "spike" => new SpikeProfile(
                def.Users ?? 10,
                def.PeakUsers ?? 100,
                TimeSpan.FromSeconds(def.SpikeIntervalSeconds ?? 30),
                TimeSpan.FromSeconds(def.SpikeDurationSeconds ?? 5),
                TimeSpan.FromSeconds(def.DurationSeconds ?? 300)),

            _ => throw new InvalidOperationException($"Unknown load profile type: {def.Type}")
        };
    }
}

// ─── YAML/JSON DTOs ────────────────────────────────────────────────

public sealed class ScenarioDefinition
{
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Protocol { get; set; } = "http";
    public LoadProfileDefinition LoadProfile { get; set; } = new();
    public List<StepDefinition> Steps { get; set; } = new();
    public List<AssertionDefinition> Assertions { get; set; } = new();
    public DataFeederDefinition? DataFeeder { get; set; }
    public Dictionary<string, string> Variables { get; set; } = new();
}

public sealed class LoadProfileDefinition
{
    public string Type { get; set; } = "constant";
    public int? Users { get; set; }
    public int? FromUsers { get; set; }
    public int? ToUsers { get; set; }
    public int? PeakUsers { get; set; }
    public double? DurationSeconds { get; set; }
    public double? SpikeIntervalSeconds { get; set; }
    public double? SpikeDurationSeconds { get; set; }
    public List<StageDefinition>? Stages { get; set; }
}

public sealed class StageDefinition
{
    public int Users { get; set; }
    public double DurationSeconds { get; set; }
}

public sealed class StepDefinition
{
    public string Name { get; set; } = string.Empty;
    public string Type { get; set; } = "http_request";
    public string Method { get; set; } = "GET";
    public string Url { get; set; } = string.Empty;
    public Dictionary<string, string> Headers { get; set; } = new();
    public string? Body { get; set; }
    public string? ContentType { get; set; }
    public double? ThinkTimeMs { get; set; }
    public double? TimeoutSeconds { get; set; }
    public List<ExtractorDefinition> Extractors { get; set; } = new();
    public Dictionary<string, object> Properties { get; set; } = new();

    // ─── Step-level response validation ────────────────────────
    // By default the protocol handler decides success/failure based on
    // HTTP status codes (2xx = success). These optional fields let the
    // scenario author override that logic per step.

    /// <summary>
    /// If set, only these HTTP status codes are considered successful.
    /// E.g. [200, 201] — a 301 redirect would be marked as error.
    /// When null/empty, the protocol handler's default logic is used.
    /// </summary>
    public List<int>? ExpectedStatusCodes { get; set; }

    /// <summary>
    /// A regex pattern that MUST match the response body for the request
    /// to be considered successful. If it doesn't match, the request is
    /// marked as failed even if the HTTP status code was 2xx.
    /// E.g. "\"success\"\\s*:\\s*true" to require a JSON success flag.
    /// </summary>
    public string? SuccessPattern { get; set; }

    /// <summary>
    /// A regex pattern that, if it matches the response body, marks the
    /// request as failed — even if the HTTP status code was 2xx.
    /// E.g. "\"error\"\\s*:" or "Access Denied|403 Forbidden".
    /// </summary>
    public string? FailurePattern { get; set; }
}

/// <summary>
/// Defines how to extract a value from a response and store it in a variable.
/// Supported types: regex, json_path, header, cookie.
/// </summary>
public sealed class ExtractorDefinition
{
    /// <summary>
    /// Extraction type: "regex", "json_path", "header", or "cookie".
    /// </summary>
    public string Type { get; set; } = "regex";

    /// <summary>
    /// Variable name to store the extracted value (used as {{name}} in subsequent steps).
    /// </summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>
    /// Extraction pattern — meaning depends on type:
    ///   regex     → regular expression with capture group(s)
    ///   json_path → dot-notation path (e.g. "data.id" or "items[0].name")
    ///   header    → response header name (e.g. "Location")
    ///   cookie    → cookie name (e.g. "sessionId")
    /// </summary>
    public string Pattern { get; set; } = string.Empty;

    /// <summary>
    /// Source of the data to extract from: "body" (default), "header", "cookie".
    /// Only used for regex type; json_path always reads body, header/cookie read their respective sources.
    /// </summary>
    public string Source { get; set; } = "body";

    /// <summary>
    /// Default value if extraction fails. If null, the variable is left unchanged.
    /// </summary>
    public string? DefaultValue { get; set; }
}

public sealed class AssertionDefinition
{
    public string Type { get; set; } = string.Empty;
    public double? Percentile { get; set; }
    public double? MaxMs { get; set; }
    public double? MaxErrorRate { get; set; }
    public double? MinRps { get; set; }
}

public sealed class DataFeederDefinition
{
    public string Type { get; set; } = "csv";
    public string? FilePath { get; set; }
    public string? Strategy { get; set; } = "round_robin";
    public List<Dictionary<string, object>>? Data { get; set; }
}
