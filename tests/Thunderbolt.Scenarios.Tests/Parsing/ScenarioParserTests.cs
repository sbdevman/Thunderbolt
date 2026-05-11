using FluentAssertions;
using Thunderbolt.Scenarios.Parsing;

namespace Thunderbolt.Scenarios.Tests.Parsing;

public sealed class ScenarioParserTests
{
    private readonly ScenarioParser _parser = new();

    [Fact]
    public void ParseJson_ValidScenario_ParsesCorrectly()
    {
        var json = """
        {
            "name": "Test",
            "description": "A test",
            "protocol": "http",
            "loadProfile": { "type": "constant", "users": 10, "durationSeconds": 60 },
            "steps": [{ "name": "Step1", "method": "GET", "url": "https://example.com" }],
            "assertions": [{ "type": "error_rate", "maxErrorRate": 0.01 }]
        }
        """;

        var result = _parser.ParseJson(json);

        result.Name.Should().Be("Test");
        result.Description.Should().Be("A test");
        result.Protocol.Should().Be("http");
        result.Steps.Should().HaveCount(1);
        result.Assertions.Should().HaveCount(1);
    }

    [Fact]
    public void ParseJson_InvalidJson_Throws()
    {
        var act = () => _parser.ParseJson("not json");
        act.Should().Throw<Exception>();
    }

    [Fact]
    public void ParseJson_NullResult_Throws()
    {
        var act = () => _parser.ParseJson("null");
        act.Should().Throw<InvalidOperationException>();
    }

    [Fact]
    public void BuildLoadProfile_RampUp_Variants()
    {
        var def = new LoadProfileDefinition { Type = "rampup", FromUsers = 0, ToUsers = 100, DurationSeconds = 60 };
        ScenarioParser.BuildLoadProfile(def).Type.Should().Be(Core.Models.LoadProfileType.RampUp);

        def.Type = "ramp_up";
        ScenarioParser.BuildLoadProfile(def).Type.Should().Be(Core.Models.LoadProfileType.RampUp);

        def.Type = "ramp-up";
        ScenarioParser.BuildLoadProfile(def).Type.Should().Be(Core.Models.LoadProfileType.RampUp);
    }

    [Fact]
    public void BuildLoadProfile_Constant()
    {
        var def = new LoadProfileDefinition { Type = "constant", Users = 50, DurationSeconds = 30 };
        var profile = ScenarioParser.BuildLoadProfile(def);
        profile.Type.Should().Be(Core.Models.LoadProfileType.Constant);
        profile.GetTargetUserCount(TimeSpan.Zero).Should().Be(50);
    }

    [Fact]
    public void BuildLoadProfile_Steps()
    {
        var def = new LoadProfileDefinition
        {
            Type = "steps",
            Stages = new List<StageDefinition>
            {
                new() { Users = 10, DurationSeconds = 30 },
                new() { Users = 50, DurationSeconds = 30 }
            }
        };
        var profile = ScenarioParser.BuildLoadProfile(def);
        profile.Type.Should().Be(Core.Models.LoadProfileType.Steps);
    }

    [Fact]
    public void BuildLoadProfile_Stepped_Alias()
    {
        var def = new LoadProfileDefinition
        {
            Type = "stepped",
            Stages = new List<StageDefinition> { new() { Users = 10, DurationSeconds = 30 } }
        };
        ScenarioParser.BuildLoadProfile(def).Type.Should().Be(Core.Models.LoadProfileType.Steps);
    }

    [Fact]
    public void BuildLoadProfile_Spike()
    {
        var def = new LoadProfileDefinition
        {
            Type = "spike", Users = 10, PeakUsers = 100,
            SpikeIntervalSeconds = 30, SpikeDurationSeconds = 5, DurationSeconds = 300
        };
        ScenarioParser.BuildLoadProfile(def).Type.Should().Be(Core.Models.LoadProfileType.Spike);
    }

    [Fact]
    public void BuildLoadProfile_Unknown_Throws()
    {
        var def = new LoadProfileDefinition { Type = "unknown" };
        var act = () => ScenarioParser.BuildLoadProfile(def);
        act.Should().Throw<InvalidOperationException>().WithMessage("*unknown*");
    }

    [Fact]
    public void BuildLoadProfile_RampUp_DefaultValues()
    {
        var def = new LoadProfileDefinition { Type = "rampup" };
        var profile = ScenarioParser.BuildLoadProfile(def);
        profile.GetTargetUserCount(TimeSpan.Zero).Should().Be(0);
        profile.TotalDuration.Should().Be(TimeSpan.FromSeconds(60));
    }

    [Fact]
    public void ParseJson_StepDefinition_AllFields()
    {
        var json = """
        {
            "name": "Test",
            "loadProfile": { "type": "constant" },
            "steps": [{
                "name": "S1",
                "type": "http_request",
                "method": "POST",
                "url": "https://api.test.com",
                "body": "{\"key\":\"val\"}",
                "contentType": "application/json",
                "thinkTimeMs": 200,
                "timeoutSeconds": 10,
                "expectedStatusCodes": [200, 201],
                "successPattern": "ok",
                "failurePattern": "error"
            }]
        }
        """;

        var result = _parser.ParseJson(json);
        var step = result.Steps[0];
        step.Method.Should().Be("POST");
        step.Body.Should().Contain("key");
        step.ContentType.Should().Be("application/json");
        step.ThinkTimeMs.Should().Be(200);
        step.TimeoutSeconds.Should().Be(10);
        step.ExpectedStatusCodes.Should().Contain(201);
        step.SuccessPattern.Should().Be("ok");
        step.FailurePattern.Should().Be("error");
    }

    [Fact]
    public void ParseJson_DataFeeder()
    {
        var json = """
        {
            "name": "Test",
            "loadProfile": { "type": "constant" },
            "steps": [{ "name": "S1", "url": "https://test.com" }],
            "dataFeeder": {
                "type": "csv",
                "filePath": "/data/users.csv",
                "strategy": "random",
                "data": [{ "name": "Alice" }]
            }
        }
        """;

        var result = _parser.ParseJson(json);
        result.DataFeeder.Should().NotBeNull();
        result.DataFeeder!.Type.Should().Be("csv");
        result.DataFeeder.Strategy.Should().Be("random");
    }

    [Fact]
    public void ParseJson_Variables()
    {
        var json = """
        {
            "name": "Test",
            "loadProfile": { "type": "constant" },
            "steps": [{ "name": "S1", "url": "https://test.com" }],
            "variables": { "baseUrl": "https://api.example.com" }
        }
        """;

        var result = _parser.ParseJson(json);
        result.Variables.Should().ContainKey("baseUrl");
    }
}

