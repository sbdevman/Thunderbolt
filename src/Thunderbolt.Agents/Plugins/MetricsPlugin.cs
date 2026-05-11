using System.ComponentModel;
using System.Text.Json;
using Microsoft.SemanticKernel;
using Thunderbolt.Core.Models;
using Thunderbolt.Metrics.Queries;

namespace Thunderbolt.Agents.Plugins;

/// <summary>
/// Semantic Kernel plugin that exposes metrics query capabilities to AI agents.
/// Agents call these functions to fetch time-series metrics from InfluxDB.
/// </summary>
public sealed class MetricsPlugin
{
    private readonly InfluxMetricsQueryService _queryService;
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    public MetricsPlugin(InfluxMetricsQueryService queryService)
    {
        _queryService = queryService;
    }

    [KernelFunction("get_test_metrics")]
    [Description("Gets aggregated time-series metrics (latency percentiles, RPS, error count) for a load test over a time window. Returns metrics bucketed at the specified window size.")]
    public async Task<string> GetTestMetricsAsync(
        [Description("The load test ID")] string testId,
        [Description("The tenant ID")] string tenantId,
        [Description("Start of time range (ISO 8601)")] string fromUtc,
        [Description("End of time range (ISO 8601)")] string toUtc,
        [Description("Window size for aggregation, e.g. '5s', '1m'")] string windowSize = "5s")
    {
        var from = DateTimeOffset.Parse(fromUtc);
        var to = DateTimeOffset.Parse(toUtc);

        var buckets = await _queryService.GetTestMetricsAsync(testId, tenantId, from, to, windowSize);
        return FormatBuckets(buckets);
    }

    [KernelFunction("get_latest_metrics")]
    [Description("Gets the most recent metrics snapshot for a running or recently completed load test.")]
    public async Task<string> GetLatestMetricsAsync(
        [Description("The load test ID")] string testId,
        [Description("The tenant ID")] string tenantId)
    {
        var bucket = await _queryService.GetLatestMetricsAsync(testId, tenantId);
        if (bucket is null)
            return "No metrics found for this test.";

        return JsonSerializer.Serialize(new
        {
            bucket.WindowStart,
            bucket.TotalRequests,
            bucket.ErrorCount,
            ErrorRate = bucket.TotalRequests > 0
                ? Math.Round((double)bucket.ErrorCount / bucket.TotalRequests * 100, 2)
                : 0,
            bucket.MinMs,
            bucket.MaxMs,
            bucket.AvgMs,
            bucket.P50Ms,
            bucket.P75Ms,
            bucket.P90Ms,
            bucket.P95Ms,
            bucket.P99Ms,
            bucket.RequestsPerSecond,
            bucket.ActiveVirtualUsers
        }, JsonOptions);
    }

    private static string FormatBuckets(IReadOnlyList<MetricsBucket> buckets)
    {
        if (buckets.Count == 0)
            return "No metrics data found for the specified time range.";

        var formatted = buckets.Select(b => new
        {
            b.WindowStart,
            b.TotalRequests,
            b.ErrorCount,
            b.AvgMs,
            b.P50Ms,
            b.P90Ms,
            b.P95Ms,
            b.P99Ms,
            b.RequestsPerSecond,
            b.ActiveVirtualUsers
        });

        return JsonSerializer.Serialize(formatted, JsonOptions);
    }
}

