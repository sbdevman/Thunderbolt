using Marten;
using Thunderbolt.Agents.Agents;
using Thunderbolt.Api.Contracts;
using Thunderbolt.Core.Events;
using Thunderbolt.Core.Tenancy;

namespace Thunderbolt.Api.Endpoints;

public static class AiEndpoints
{
    public static RouteGroupBuilder MapAiEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/ai")
            .WithTags("AI Agents")
            .RequireAuthorization();

        group.MapPost("/generate-scenario", GenerateScenario)
            .WithName("AiGenerateScenario")
            .Produces<AiScenarioResponse>(StatusCodes.Status200OK)
            .Produces<ApiError>(StatusCodes.Status400BadRequest);

        group.MapPost("/generate-and-register-scenario", GenerateAndRegisterScenario)
            .WithName("AiGenerateAndRegisterScenario")
            .Produces<AiScenarioRegisteredResponse>(StatusCodes.Status201Created)
            .Produces<ApiError>(StatusCodes.Status400BadRequest);

        group.MapPost("/analyze-test/{testId}", AnalyzeTest)
            .WithName("AiAnalyzeTest")
            .Produces<AiAnalysisResponse>(StatusCodes.Status200OK)
            .Produces<ApiError>(StatusCodes.Status400BadRequest);

        group.MapPost("/recommend-assertions/{scenarioId}", RecommendAssertions)
            .WithName("AiRecommendAssertions")
            .Produces<AiSloResponse>(StatusCodes.Status200OK)
            .Produces<ApiError>(StatusCodes.Status400BadRequest);

        group.MapPost("/plan-tests", PlanTests)
            .WithName("AiPlanTests")
            .Produces<AiTestPlanResponse>(StatusCodes.Status200OK)
            .Produces<ApiError>(StatusCodes.Status400BadRequest);

        group.MapPost("/compare-tests", CompareTests)
            .WithName("AiCompareTests")
            .Produces<AiComparisonResponse>(StatusCodes.Status200OK)
            .Produces<ApiError>(StatusCodes.Status400BadRequest);

        return group;
    }

    // ─── Generate Scenario ─────────────────────────────────────────

    private static async Task<IResult> GenerateScenario(
        AiPromptRequest request,
        ITenantContext tenantContext,
        ScenarioGeneratorAgent agent,
        ILogger<ScenarioGeneratorAgent> logger,
        CancellationToken ct)
    {
        if (!tenantContext.IsResolved)
            return Results.BadRequest(new ApiError("TENANT_REQUIRED", "Tenant context not resolved"));

        if (string.IsNullOrWhiteSpace(request.Prompt))
            return Results.BadRequest(new ApiError("VALIDATION_ERROR", "Prompt is required"));

        try
        {
            var result = await agent.GenerateAsync(request.Prompt, ct);

            return Results.Ok(new AiScenarioResponse(
                result.ScenarioJson,
                result.RawResponse,
                result.Success));
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "AI scenario generation failed");
            return Results.Json(
                new ApiError("AI_SERVICE_ERROR",
                    $"AI scenario generation failed: {ex.Message}. Check that the AI provider is properly configured in Thunderbolt:Ai settings."),
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }

    // ─── Generate + Auto-Register Scenario ─────────────────────────

    private static async Task<IResult> GenerateAndRegisterScenario(
        AiPromptRequest request,
        ITenantContext tenantContext,
        ScenarioGeneratorAgent agent,
        IDocumentStore store,
        ILogger<ScenarioGeneratorAgent> logger,
        CancellationToken ct)
    {
        if (!tenantContext.IsResolved)
            return Results.BadRequest(new ApiError("TENANT_REQUIRED", "Tenant context not resolved"));

        if (string.IsNullOrWhiteSpace(request.Prompt))
            return Results.BadRequest(new ApiError("VALIDATION_ERROR", "Prompt is required"));

        try
        {
            var result = await agent.GenerateAsync(request.Prompt, ct);
            if (!result.Success || result.ScenarioJson is null)
            {
                return Results.BadRequest(new ApiError("AI_GENERATION_FAILED",
                    $"Failed to generate scenario. Response: {result.RawResponse}"));
            }

            // Parse a name from the JSON for the scenario
            var scenarioName = $"AI-Generated-{DateTimeOffset.UtcNow:yyyyMMdd-HHmmss}";
            try
            {
                var doc = System.Text.Json.JsonDocument.Parse(result.ScenarioJson);
                if (doc.RootElement.TryGetProperty("name", out var nameProp))
                    scenarioName = nameProp.GetString() ?? scenarioName;
            }
            catch
            {
                // Keep default name
            }

            var scenarioId = Guid.NewGuid().ToString("N");
            await using var session = store.LightweightSession(tenantContext.TenantId);
            session.Events.StartStream(scenarioId, new ScenarioRegistered(
                scenarioId, tenantContext.TenantId, scenarioName,
                "http", result.ScenarioJson, DateTimeOffset.UtcNow));
            await session.SaveChangesAsync(ct);

            return Results.Created($"/api/v1/scenarios/{scenarioId}",
                new AiScenarioRegisteredResponse(scenarioId, scenarioName, result.ScenarioJson));
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "AI scenario generation and registration failed");
            return Results.Json(
                new ApiError("AI_SERVICE_ERROR",
                    $"AI scenario generation failed: {ex.Message}. Check that the AI provider is properly configured in Thunderbolt:Ai settings."),
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }

    // ─── Analyze Test ──────────────────────────────────────────────

    private static async Task<IResult> AnalyzeTest(
        string testId,
        ITenantContext tenantContext,
        MetricsAnalystAgent agent,
        CancellationToken ct)
    {
        if (!tenantContext.IsResolved)
            return Results.BadRequest(new ApiError("TENANT_REQUIRED", "Tenant context not resolved"));

        try
        {
            var result = await agent.AnalyzeTestAsync(testId, tenantContext.TenantId, ct);

            return Results.Ok(new AiAnalysisResponse(
                result.TestId, result.Report, result.GeneratedAt));
        }
        catch (Exception ex)
        {
            return Results.Json(
                new ApiError("AI_SERVICE_ERROR",
                    $"AI test analysis failed: {ex.Message}. Check that the AI provider is properly configured."),
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }

    // ─── Recommend Assertions / SLOs ───────────────────────────────

    private static async Task<IResult> RecommendAssertions(
        string scenarioId,
        ITenantContext tenantContext,
        SloAdvisorAgent agent,
        CancellationToken ct)
    {
        if (!tenantContext.IsResolved)
            return Results.BadRequest(new ApiError("TENANT_REQUIRED", "Tenant context not resolved"));

        try
        {
            var result = await agent.RecommendAsync(scenarioId, tenantContext.TenantId, ct);

            return Results.Ok(new AiSloResponse(
                result.ScenarioId, result.Report, result.GeneratedAt));
        }
        catch (Exception ex)
        {
            return Results.Json(
                new ApiError("AI_SERVICE_ERROR",
                    $"AI SLO recommendation failed: {ex.Message}. Check that the AI provider is properly configured."),
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }

    // ─── Multi-Agent Test Planner ──────────────────────────────────

    private static async Task<IResult> PlanTests(
        AiTestPlanRequest request,
        ITenantContext tenantContext,
        TestPlannerAgent agent,
        CancellationToken ct)
    {
        if (!tenantContext.IsResolved)
            return Results.BadRequest(new ApiError("TENANT_REQUIRED", "Tenant context not resolved"));

        if (string.IsNullOrWhiteSpace(request.SystemDescription))
            return Results.BadRequest(new ApiError("VALIDATION_ERROR", "SystemDescription is required"));

        try
        {
            var result = await agent.PlanAsync(
                request.SystemDescription, tenantContext.TenantId, ct);

            return Results.Ok(new AiTestPlanResponse(
                result.Conversation, result.FinalReport, result.GeneratedAt));
        }
        catch (Exception ex)
        {
            return Results.Json(
                new ApiError("AI_SERVICE_ERROR",
                    $"AI test planning failed: {ex.Message}. Check that the AI provider is properly configured."),
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }

    // ─── Compare Tests ──────────────────────────────────────────────

    private static async Task<IResult> CompareTests(
        CompareTestsRequest request,
        ITenantContext tenantContext,
        TestComparisonAgent agent,
        CancellationToken ct)
    {
        if (!tenantContext.IsResolved)
            return Results.BadRequest(new ApiError("TENANT_REQUIRED", "Tenant context not resolved"));

        if (string.IsNullOrWhiteSpace(request.BaselineTestId))
            return Results.BadRequest(new ApiError("VALIDATION_ERROR", "BaselineTestId is required"));

        if (string.IsNullOrWhiteSpace(request.CandidateTestId))
            return Results.BadRequest(new ApiError("VALIDATION_ERROR", "CandidateTestId is required"));

        if (request.BaselineTestId == request.CandidateTestId)
            return Results.BadRequest(new ApiError("VALIDATION_ERROR", "Cannot compare a test with itself"));

        try
        {
            var result = await agent.CompareAsync(
                request.BaselineTestId, request.CandidateTestId, tenantContext.TenantId, ct);

            return Results.Ok(new AiComparisonResponse(
            result.BaselineTestId,
            result.CandidateTestId,
            result.Report,
            new ComparisonDataResponse(
                result.HumanComparison.BaselineTestName,
                result.HumanComparison.CandidateTestName,
                result.HumanComparison.SameScenario,
                result.HumanComparison.ScenarioId,
                result.HumanComparison.BaselineTotalRequests,
                result.HumanComparison.CandidateTotalRequests,
                result.HumanComparison.BaselineErrorRate,
                result.HumanComparison.CandidateErrorRate,
                result.HumanComparison.BaselineDurationSeconds,
                result.HumanComparison.CandidateDurationSeconds,
                result.HumanComparison.BaselineWorkerCount,
                result.HumanComparison.CandidateWorkerCount,
                result.HumanComparison.BaselineVirtualUsers,
                result.HumanComparison.CandidateVirtualUsers,
                result.HumanComparison.BaselineAssertionsPassed,
                result.HumanComparison.CandidateAssertionsPassed,
                result.HumanComparison.BaselineP50Ms,
                result.HumanComparison.CandidateP50Ms,
                result.HumanComparison.BaselineP90Ms,
                result.HumanComparison.CandidateP90Ms,
                result.HumanComparison.BaselineP95Ms,
                result.HumanComparison.CandidateP95Ms,
                result.HumanComparison.BaselineP99Ms,
                result.HumanComparison.CandidateP99Ms,
                result.HumanComparison.BaselineRps,
                result.HumanComparison.CandidateRps),
            result.GeneratedAt));
        }
        catch (Exception ex)
        {
            return Results.Json(
                new ApiError("AI_SERVICE_ERROR",
                    $"AI test comparison failed: {ex.Message}. Check that the AI provider is properly configured."),
                statusCode: StatusCodes.Status503ServiceUnavailable);
        }
    }
}

// ─── AI Endpoint Contracts ─────────────────────────────────────────

public sealed record AiPromptRequest(string Prompt);

public sealed record AiTestPlanRequest(string SystemDescription);

public sealed record AiScenarioResponse(
    string? ScenarioJson,
    string RawResponse,
    bool Success);

public sealed record AiScenarioRegisteredResponse(
    string ScenarioId,
    string ScenarioName,
    string ScenarioJson);

public sealed record AiAnalysisResponse(
    string TestId,
    string Report,
    DateTimeOffset GeneratedAt);

public sealed record AiSloResponse(
    string ScenarioId,
    string Report,
    DateTimeOffset GeneratedAt);

public sealed record AiTestPlanResponse(
    IReadOnlyList<string> Conversation,
    string FinalReport,
    DateTimeOffset GeneratedAt);

public sealed record CompareTestsRequest(
    string BaselineTestId,
    string CandidateTestId);

public sealed record AiComparisonResponse(
    string BaselineTestId,
    string CandidateTestId,
    string Report,
    ComparisonDataResponse HumanComparison,
    DateTimeOffset GeneratedAt);

public sealed record ComparisonDataResponse(
    string BaselineTestName,
    string CandidateTestName,
    bool SameScenario,
    string? ScenarioId,
    long BaselineTotalRequests,
    long CandidateTotalRequests,
    double BaselineErrorRate,
    double CandidateErrorRate,
    double? BaselineDurationSeconds,
    double? CandidateDurationSeconds,
    int BaselineWorkerCount,
    int CandidateWorkerCount,
    int BaselineVirtualUsers,
    int CandidateVirtualUsers,
    bool? BaselineAssertionsPassed,
    bool? CandidateAssertionsPassed,
    double? BaselineP50Ms,
    double? CandidateP50Ms,
    double? BaselineP90Ms,
    double? CandidateP90Ms,
    double? BaselineP95Ms,
    double? CandidateP95Ms,
    double? BaselineP99Ms,
    double? CandidateP99Ms,
    double? BaselineRps,
    double? CandidateRps);

