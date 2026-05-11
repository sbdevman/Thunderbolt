using InfluxDB.Client;
using Microsoft.Extensions.Logging;
using Thunderbolt.Core.Models;
using Thunderbolt.Metrics.Configuration;

namespace Thunderbolt.Metrics.Queries;

/// <summary>
/// Queries InfluxDB for historical test metrics using Flux queries.
/// </summary>
public sealed class InfluxMetricsQueryService : IDisposable
{
    private readonly InfluxDBClient _client;
    private readonly InfluxDbOptions _options;
    private readonly ILogger<InfluxMetricsQueryService> _logger;

    public InfluxMetricsQueryService(InfluxDbOptions options, ILogger<InfluxMetricsQueryService> logger)
    {
        _options = options;
        _logger = logger;
        _client = new InfluxDBClient(options.Url, options.Token);
    }

    /// <summary>
    /// Get aggregated test summary over a time range.
    /// </summary>
    public async Task<IReadOnlyList<MetricsBucket>> GetTestMetricsAsync(
        string testId,
        string tenantId,
        DateTimeOffset from,
        DateTimeOffset to,
        string windowSize = "5s",
        CancellationToken ct = default)
    {
        var flux = $"""
            from(bucket: "{_options.Bucket}")
              |> range(start: {from:yyyy-MM-dd'T'HH:mm:ss'Z'}, stop: {to:yyyy-MM-dd'T'HH:mm:ss'Z'})
              |> filter(fn: (r) => r["_measurement"] == "test_summary")
              |> filter(fn: (r) => r["test_id"] == "{EscapeFlux(testId)}")
              |> filter(fn: (r) => r["tenant_id"] == "{EscapeFlux(tenantId)}")
              |> aggregateWindow(every: {windowSize}, fn: last, createEmpty: false)
              |> group()
              |> pivot(rowKey: ["_time"], columnKey: ["_field"], valueColumn: "_value")
              |> group()
              |> sort(columns: ["_time"])
              |> yield(name: "results")
            """;

        var queryApi = _client.GetQueryApi();
        var tables = await queryApi.QueryAsync(flux, _options.Organization, ct);

        var buckets = new List<MetricsBucket>();

        foreach (var record in tables.SelectMany(t => t.Records))
        {
            // Map Flux records back to MetricsBucket
            var bucket = new MetricsBucket
            {
                WindowStart = record.GetTimeInDateTime() is { } dt
                    ? new DateTimeOffset(dt, TimeSpan.Zero)
                    : DateTimeOffset.UtcNow,
                WindowSize = TimeSpan.FromSeconds(5),
                TestId = testId,
                ScenarioId = record.GetValueByKey("scenario_id")?.ToString() ?? "",
                TenantId = tenantId,
                TotalRequests = Convert.ToInt64(record.GetValueByKey("total_requests") ?? 0),
                ErrorCount = Convert.ToInt64(record.GetValueByKey("error_count") ?? 0),
                MinMs = Convert.ToDouble(record.GetValueByKey("min_ms") ?? 0),
                MaxMs = Convert.ToDouble(record.GetValueByKey("max_ms") ?? 0),
                AvgMs = Convert.ToDouble(record.GetValueByKey("avg_ms") ?? 0),
                P50Ms = Convert.ToDouble(record.GetValueByKey("p50_ms") ?? 0),
                P75Ms = Convert.ToDouble(record.GetValueByKey("p75_ms") ?? 0),
                P90Ms = Convert.ToDouble(record.GetValueByKey("p90_ms") ?? 0),
                P95Ms = Convert.ToDouble(record.GetValueByKey("p95_ms") ?? 0),
                P99Ms = Convert.ToDouble(record.GetValueByKey("p99_ms") ?? 0),
                RequestsPerSecond = Convert.ToDouble(record.GetValueByKey("rps") ?? 0),
                ActiveVirtualUsers = Convert.ToInt32(record.GetValueByKey("active_vus") ?? 0),
                BytesSent = Convert.ToInt64(record.GetValueByKey("bytes_sent") ?? 0),
                BytesReceived = Convert.ToInt64(record.GetValueByKey("bytes_recv") ?? 0)
            };
            buckets.Add(bucket);
        }

        return buckets;
    }

    /// <summary>
    /// Get the latest metrics snapshot for a test (running or completed).
    /// Searches the entire retention period to find the last recorded data point.
    /// </summary>
    public async Task<MetricsBucket?> GetLatestMetricsAsync(
        string testId,
        string tenantId,
        CancellationToken ct = default)
    {
        var flux = $"""
            from(bucket: "{_options.Bucket}")
              |> range(start: 0)
              |> filter(fn: (r) => r["_measurement"] == "test_summary")
              |> filter(fn: (r) => r["test_id"] == "{EscapeFlux(testId)}")
              |> filter(fn: (r) => r["tenant_id"] == "{EscapeFlux(tenantId)}")
              |> group()
              |> pivot(rowKey: ["_time"], columnKey: ["_field"], valueColumn: "_value")
              |> group()
              |> sort(columns: ["_time"], desc: true)
              |> limit(n: 1)
            """;

        var queryApi = _client.GetQueryApi();
        var tables = await queryApi.QueryAsync(flux, _options.Organization, ct);
        var record = tables.SelectMany(t => t.Records).FirstOrDefault();

        if (record == null)
        {
            return null;
        }

        return new MetricsBucket
        {
            WindowStart = record.GetTimeInDateTime() is { } dt
                ? new DateTimeOffset(dt, TimeSpan.Zero)
                : DateTimeOffset.UtcNow,
            WindowSize = TimeSpan.FromSeconds(5),
            TestId = testId,
            ScenarioId = record.GetValueByKey("scenario_id")?.ToString() ?? "",
            TenantId = tenantId,
            TotalRequests = Convert.ToInt64(record.GetValueByKey("total_requests") ?? 0),
            ErrorCount = Convert.ToInt64(record.GetValueByKey("error_count") ?? 0),
            MinMs = Convert.ToDouble(record.GetValueByKey("min_ms") ?? 0),
            MaxMs = Convert.ToDouble(record.GetValueByKey("max_ms") ?? 0),
            AvgMs = Convert.ToDouble(record.GetValueByKey("avg_ms") ?? 0),
            P50Ms = Convert.ToDouble(record.GetValueByKey("p50_ms") ?? 0),
            P75Ms = Convert.ToDouble(record.GetValueByKey("p75_ms") ?? 0),
            P90Ms = Convert.ToDouble(record.GetValueByKey("p90_ms") ?? 0),
            P95Ms = Convert.ToDouble(record.GetValueByKey("p95_ms") ?? 0),
            P99Ms = Convert.ToDouble(record.GetValueByKey("p99_ms") ?? 0),
            RequestsPerSecond = Convert.ToDouble(record.GetValueByKey("rps") ?? 0),
            ActiveVirtualUsers = Convert.ToInt32(record.GetValueByKey("active_vus") ?? 0),
            BytesSent = Convert.ToInt64(record.GetValueByKey("bytes_sent") ?? 0),
            BytesReceived = Convert.ToInt64(record.GetValueByKey("bytes_recv") ?? 0)
        };
    }

    /// <summary>
    /// Escape user input for Flux queries to prevent injection.
    /// </summary>
    private static string EscapeFlux(string input) =>
        input.Replace("\\", "\\\\").Replace("\"", "\\\"");

    public void Dispose() => _client.Dispose();
}
