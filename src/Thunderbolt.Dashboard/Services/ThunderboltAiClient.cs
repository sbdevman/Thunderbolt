using System.Net.Http.Json;

namespace Thunderbolt.Dashboard.Services;

/// <summary>
/// HTTP client for the Thunderbolt AI Agent API endpoints.
/// Used by dashboard pages to interact with AI agents.
/// </summary>
public sealed class ThunderboltAiClient
{
    private readonly HttpClient _http;

    public ThunderboltAiClient(HttpClient http)
    {
        _http = http;
        _http.Timeout = TimeSpan.FromMinutes(3); // AI calls can take longer
    }

    public async Task<AiScenarioResponseDto?> GenerateScenarioAsync(string prompt)
    {
        var response = await _http.PostAsJsonAsync("api/v1/ai/generate-scenario", new { prompt });
        await EnsureSuccessOrThrowAsync(response);
        return await response.Content.ReadFromJsonAsync<AiScenarioResponseDto>();
    }

    public async Task<AiScenarioRegisteredDto?> GenerateAndRegisterScenarioAsync(string prompt)
    {
        var response = await _http.PostAsJsonAsync("api/v1/ai/generate-and-register-scenario", new { prompt });
        await EnsureSuccessOrThrowAsync(response);
        return await response.Content.ReadFromJsonAsync<AiScenarioRegisteredDto>();
    }

    public async Task<AiAnalysisResponseDto?> AnalyzeTestAsync(string testId)
    {
        var response = await _http.PostAsync($"api/v1/ai/analyze-test/{testId}", null);
        await EnsureSuccessOrThrowAsync(response);
        return await response.Content.ReadFromJsonAsync<AiAnalysisResponseDto>();
    }

    public async Task<AiSloResponseDto?> RecommendAssertionsAsync(string scenarioId)
    {
        var response = await _http.PostAsync($"api/v1/ai/recommend-assertions/{scenarioId}", null);
        await EnsureSuccessOrThrowAsync(response);
        return await response.Content.ReadFromJsonAsync<AiSloResponseDto>();
    }

    public async Task<AiTestPlanResponseDto?> PlanTestsAsync(string systemDescription)
    {
        var response = await _http.PostAsJsonAsync("api/v1/ai/plan-tests",
            new { systemDescription });
        await EnsureSuccessOrThrowAsync(response);
        return await response.Content.ReadFromJsonAsync<AiTestPlanResponseDto>();
    }

    public async Task<AiComparisonResponseDto?> CompareTestsAsync(string baselineTestId, string candidateTestId)
    {
        var response = await _http.PostAsJsonAsync("api/v1/ai/compare-tests",
            new { baselineTestId, candidateTestId });
        await EnsureSuccessOrThrowAsync(response);
        return await response.Content.ReadFromJsonAsync<AiComparisonResponseDto>();
    }

    /// <summary>
    /// Reads the API error body and throws a descriptive exception instead of a generic HttpRequestException.
    /// </summary>
    private static async Task EnsureSuccessOrThrowAsync(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode) return;

        // Try to read the structured error from the API
        try
        {
            var error = await response.Content.ReadFromJsonAsync<ApiErrorDto>();
            if (error is not null && !string.IsNullOrWhiteSpace(error.Message))
            {
                throw new ApiException(error.Message);
            }
        }
        catch (ApiException)
        {
            throw; // Re-throw our own exception
        }
        catch
        {
            // Could not parse error body — fall through
        }

        // Fallback: generic message with status code
        throw new ApiException($"AI service request failed with status {(int)response.StatusCode} ({response.ReasonPhrase})");
    }
}

// ─── AI DTOs ───────────────────────────────────────────────────

public sealed record AiScenarioResponseDto(
    string? ScenarioJson,
    string RawResponse,
    bool Success);

public sealed record AiScenarioRegisteredDto(
    string ScenarioId,
    string ScenarioName,
    string ScenarioJson);

public sealed record AiAnalysisResponseDto(
    string TestId,
    string Report,
    DateTimeOffset GeneratedAt);

public sealed record AiSloResponseDto(
    string ScenarioId,
    string Report,
    DateTimeOffset GeneratedAt);

public sealed record AiTestPlanResponseDto(
    IReadOnlyList<string> Conversation,
    string FinalReport,
    DateTimeOffset GeneratedAt);

public sealed record AiComparisonResponseDto(
    string BaselineTestId,
    string CandidateTestId,
    string Report,
    ComparisonDataDto HumanComparison,
    DateTimeOffset GeneratedAt);

public sealed record ComparisonDataDto(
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

