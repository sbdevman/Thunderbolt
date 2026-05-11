using System.Net.Http.Json;

namespace Thunderbolt.Dashboard.Services;

/// <summary>
/// HTTP client for the Thunderbolt REST API. Used by dashboard pages
/// to fetch data and issue commands.
/// </summary>
public sealed class ThunderboltApiClient
{
    private readonly HttpClient _http;

    public ThunderboltApiClient(HttpClient http)
    {
        _http = http;
    }

    // ─── Load Tests ────────────────────────────────────────────

    public async Task<PagedResult<LoadTestDto>?> GetTestsAsync(int page = 1, int pageSize = 20)
        => await _http.GetFromJsonAsync<PagedResult<LoadTestDto>>($"api/v1/tests?page={page}&pageSize={pageSize}");

    public async Task<LoadTestDto?> GetTestAsync(string testId)
        => await _http.GetFromJsonAsync<LoadTestDto>($"api/v1/tests/{testId}");

    public async Task<TestStatusDto?> GetTestLiveStatusAsync(string testId)
        => await _http.GetFromJsonAsync<TestStatusDto>($"api/v1/tests/{testId}/status");

    public async Task<LoadTestDto?> CreateTestAsync(CreateTestRequest request)
    {
        var response = await _http.PostAsJsonAsync("api/v1/tests", request);
        if (!response.IsSuccessStatusCode)
        {
            var error = await response.Content.ReadFromJsonAsync<ApiErrorDto>();
            throw new ApiException(error?.Message ?? $"Request failed with status {response.StatusCode}");
        }
        return await response.Content.ReadFromJsonAsync<LoadTestDto>();
    }

    public async Task StopTestAsync(string testId)
    {
        var response = await _http.PostAsJsonAsync($"api/v1/tests/{testId}/stop", new { });
        if (!response.IsSuccessStatusCode)
        {
            var error = await response.Content.ReadFromJsonAsync<ApiErrorDto>();
            throw new ApiException(error?.Message ?? $"Request failed with status {response.StatusCode}");
        }
    }

    public async Task CancelTestAsync(string testId)
    {
        var response = await _http.DeleteAsync($"api/v1/tests/{testId}");
        if (!response.IsSuccessStatusCode)
        {
            var error = await response.Content.ReadFromJsonAsync<ApiErrorDto>();
            throw new ApiException(error?.Message ?? $"Request failed with status {response.StatusCode}");
        }
    }

    // ─── Scenarios ─────────────────────────────────────────────

    public async Task<PagedResult<ScenarioDto>?> GetScenariosAsync(int page = 1, int pageSize = 20)
        => await _http.GetFromJsonAsync<PagedResult<ScenarioDto>>($"api/v1/scenarios?page={page}&pageSize={pageSize}");

    public async Task<ScenarioDto?> GetScenarioAsync(string scenarioId)
        => await _http.GetFromJsonAsync<ScenarioDto>($"api/v1/scenarios/{scenarioId}");

    public async Task<ScenarioDto?> CreateScenarioAsync(CreateScenarioRequest request)
    {
        var response = await _http.PostAsJsonAsync("api/v1/scenarios", request);
        if (!response.IsSuccessStatusCode)
        {
            var error = await response.Content.ReadFromJsonAsync<ApiErrorDto>();
            throw new ApiException(error?.Message ?? $"Request failed with status {response.StatusCode}");
        }
        return await response.Content.ReadFromJsonAsync<ScenarioDto>();
    }

    public async Task DeleteScenarioAsync(string scenarioId)
    {
        var response = await _http.DeleteAsync($"api/v1/scenarios/{scenarioId}");
        if (!response.IsSuccessStatusCode)
        {
            var error = await response.Content.ReadFromJsonAsync<ApiErrorDto>();
            throw new ApiException(error?.Message ?? $"Request failed with status {response.StatusCode}");
        }
    }

    // ─── Metrics ───────────────────────────────────────────────

    public async Task<List<MetricPointDto>?> GetTestMetricsAsync(
        string testId, DateTimeOffset? from = null, DateTimeOffset? to = null)
    {
        var url = $"api/v1/metrics/tests/{testId}";
        var query = new List<string>();
        if (from.HasValue) query.Add($"from={from.Value:O}");
        if (to.HasValue) query.Add($"to={to.Value:O}");
        if (query.Count > 0) url += "?" + string.Join("&", query);

        return await _http.GetFromJsonAsync<List<MetricPointDto>>(url);
    }

    /// <summary>
    /// Get historical metrics buckets for a test over a time range.
    /// The API returns MetricsBucket objects with full percentile data.
    /// </summary>
    public async Task<List<MetricsBucketDto>?> GetTestMetricsBucketsAsync(
        string testId, DateTimeOffset from, DateTimeOffset to)
    {
        try
        {
            var url = $"api/v1/metrics/tests/{testId}?from={from:O}&to={to:O}";
            return await _http.GetFromJsonAsync<List<MetricsBucketDto>>(url);
        }
        catch
        {
            return null;
        }
    }

    public async Task<MetricsBucketDto?> GetLatestMetricsBucketAsync(string testId)
    {
        try
        {
            return await _http.GetFromJsonAsync<MetricsBucketDto>($"api/v1/metrics/tests/{testId}/latest");
        }
        catch
        {
            return null;
        }
    }
}

// ─── DTOs ──────────────────────────────────────────────────────

public sealed record LoadTestDto(
    string TestId,
    string ScenarioId,
    string TestName,
    string Description,
    string Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? StartedAt,
    DateTimeOffset? CompletedAt,
    int WorkerCount,
    int TargetVirtualUsers,
    long TotalRequests,
    long TotalErrors,
    bool? AssertionsPassed,
    double? DurationSeconds,
    string? FailureReason,
    // ─── Final metrics snapshot ───
    double AvgMs = 0,
    double MinMs = 0,
    double MaxMs = 0,
    double P50Ms = 0,
    double P75Ms = 0,
    double P90Ms = 0,
    double P95Ms = 0,
    double P99Ms = 0,
    double RequestsPerSecond = 0,
    long BytesSent = 0,
    long BytesReceived = 0);

public sealed record TestStatusDto(
    string TestId,
    string Status,
    int ActiveWorkers,
    int ActiveVirtualUsers,
    long TotalRequests,
    long TotalErrors,
    double? RequestsPerSecond,
    double? Elapsed,
    // ─── Latency percentiles ────────────────────────
    double AvgMs = 0,
    double MinMs = 0,
    double MaxMs = 0,
    double P50Ms = 0,
    double P75Ms = 0,
    double P90Ms = 0,
    double P95Ms = 0,
    double P99Ms = 0,
    double ErrorRate = 0);

public sealed record ScenarioDto(
    string ScenarioId,
    string Name,
    string Protocol,
    string DefinitionJson,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt);

public sealed record CreateTestRequest(
    string ScenarioId,
    string TestName,
    string? Description);

public sealed record CreateScenarioRequest(
    string Name,
    string Protocol,
    string DefinitionJson);

public sealed record MetricPointDto(
    string TestId,
    string MetricName,
    double Value,
    DateTimeOffset Timestamp);

public sealed record MetricsBucketDto(
    DateTimeOffset WindowStart,
    string TestId,
    long TotalRequests = 0,
    long ErrorCount = 0,
    double MinMs = 0,
    double MaxMs = 0,
    double AvgMs = 0,
    double P50Ms = 0,
    double P75Ms = 0,
    double P90Ms = 0,
    double P95Ms = 0,
    double P99Ms = 0,
    double RequestsPerSecond = 0,
    int ActiveVirtualUsers = 0,
    long BytesSent = 0,
    long BytesReceived = 0);

public sealed record PagedResult<T>(
    IReadOnlyList<T> Items,
    int Page,
    int PageSize,
    long TotalCount);

public sealed record ApiErrorDto(
    string Code,
    string Message,
    string? TraceId = null);

public sealed class ApiException(string message) : Exception(message);

// ─── SignalR Hub Messages ──────────────────────────────────────

public sealed record TestProgressHubMessage(
    string TestId,
    string TenantId,
    string Status,
    int ActiveWorkers,
    int ActiveVirtualUsers,
    long TotalRequests,
    long TotalErrors,
    double RequestsPerSecond,
    double? ElapsedSeconds,
    string? FailureReason,
    // ─── Latency percentiles (from MetricsBucket) ───
    double AvgMs = 0,
    double MinMs = 0,
    double MaxMs = 0,
    double P50Ms = 0,
    double P75Ms = 0,
    double P90Ms = 0,
    double P95Ms = 0,
    double P99Ms = 0,
    // ─── Derived summary fields ─────────────────────
    double ErrorRate = 0,
    long BytesSent = 0,
    long BytesReceived = 0);

public sealed record WorkerStatusHubMessage(
    string WorkerId,
    string NodeAddress,
    string Status,
    int ActiveVirtualUsers,
    double CpuPercent,
    long MemoryMb);

