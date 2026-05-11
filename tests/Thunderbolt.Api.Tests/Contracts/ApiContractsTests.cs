using FluentAssertions;
using Thunderbolt.Api.Contracts;
using Thunderbolt.Api.Endpoints;

namespace Thunderbolt.Api.Tests.Contracts;

public sealed class ApiContractsTests
{
    [Fact]
    public void LoadTestResponse_ConstructsWithAllFields()
    {
        var resp = new LoadTestResponse("t1", "s1", "Test", "Desc", "Running",
            DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null,
            2, 50, 1000, 5, true, 60.0, null,
            AvgMs: 10, P95Ms: 50, RequestsPerSecond: 100);

        resp.TestId.Should().Be("t1");
        resp.AvgMs.Should().Be(10);
        resp.P95Ms.Should().Be(50);
        resp.BytesSent.Should().Be(0); // default
    }

    [Fact]
    public void TestStatusLiveResponse_DefaultPercentiles_AreZero()
    {
        var resp = new TestStatusLiveResponse("t1", "Running", 2, 50, 1000, 5, 100.0, 30.0);
        resp.P50Ms.Should().Be(0);
        resp.ErrorRate.Should().Be(0);
    }

    [Fact]
    public void ApiError_WithTraceId()
    {
        var err = new ApiError("CODE", "message", "trace-123");
        err.TraceId.Should().Be("trace-123");
    }

    [Fact]
    public void ApiError_WithoutTraceId()
    {
        var err = new ApiError("CODE", "message");
        err.TraceId.Should().BeNull();
    }

    [Fact]
    public void PagedResponse_Fields()
    {
        var resp = new PagedResponse<string>(new[] { "a", "b" }, 1, 10, 100);
        resp.Items.Should().HaveCount(2);
        resp.Page.Should().Be(1);
        resp.TotalCount.Should().Be(100);
    }

    [Fact]
    public void ScenarioResponse_Fields()
    {
        var resp = new ScenarioResponse("s1", "Test", "http", "{}", DateTimeOffset.UtcNow, null);
        resp.UpdatedAt.Should().BeNull();
    }

    [Fact]
    public void CreateLoadTestRequest_RecordEquality()
    {
        var a = new CreateLoadTestRequest("s1", "Test", "desc");
        var b = new CreateLoadTestRequest("s1", "Test", "desc");
        a.Should().Be(b);
    }

    [Fact]
    public void WorkerResponse_Fields()
    {
        var resp = new WorkerResponse("w1", "addr", "Active", 10, 50.0, 1024);
        resp.WorkerId.Should().Be("w1");
    }

    [Fact]
    public void TestProgressHubMessage_Defaults()
    {
        var msg = new TestProgressHubMessage("t1", "ten", "Running", 2, 50, 1000, 5, 100.0, 30.0, null);
        msg.AvgMs.Should().Be(0);
        msg.ErrorRate.Should().Be(0);
        msg.BytesSent.Should().Be(0);
    }

    [Fact]
    public void AiPromptRequest_RecordEquality()
    {
        var a = new AiPromptRequest("test prompt");
        var b = new AiPromptRequest("test prompt");
        a.Should().Be(b);
    }

    [Fact]
    public void AiScenarioResponse_Fields()
    {
        var resp = new AiScenarioResponse("{}", "raw", true);
        resp.Success.Should().BeTrue();
        resp.ScenarioJson.Should().Be("{}");
    }

    [Fact]
    public void CompareTestsRequest_Fields()
    {
        var req = new CompareTestsRequest("base", "candidate");
        req.BaselineTestId.Should().Be("base");
        req.CandidateTestId.Should().Be("candidate");
    }
}

