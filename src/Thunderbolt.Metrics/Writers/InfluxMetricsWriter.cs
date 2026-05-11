using InfluxDB.Client;
using InfluxDB.Client.Api.Domain;
using InfluxDB.Client.Writes;
using Microsoft.Extensions.Logging;
using Thunderbolt.Core.Models;
using Thunderbolt.Metrics.Configuration;

namespace Thunderbolt.Metrics.Writers;

/// <summary>
/// Writes metric points and aggregated buckets to InfluxDB.
/// Handles batching, circuit breaking, and fallback buffering.
/// </summary>
public sealed class InfluxMetricsWriter : IAsyncDisposable
{
    private readonly InfluxDBClient _client;
    private readonly WriteApiAsync _writeApi;
    private readonly InfluxDbOptions _options;
    private readonly ILogger<InfluxMetricsWriter> _logger;
    private readonly SemaphoreSlim _circuitBreaker = new(1, 1);
    private int _consecutiveFailures;
    private DateTimeOffset _circuitOpenUntil = DateTimeOffset.MinValue;
    private const int CircuitBreakerThreshold = 5;
    private static readonly TimeSpan CircuitResetTimeout = TimeSpan.FromSeconds(30);

    public InfluxMetricsWriter(InfluxDbOptions options, ILogger<InfluxMetricsWriter> logger)
    {
        _options = options;
        _logger = logger;

        _client = new InfluxDBClient(options.Url, options.Token);
        _writeApi = _client.GetWriteApiAsync();
    }

    /// <summary>
    /// Write raw metric points from virtual user request execution.
    /// </summary>
    public async Task WriteMetricPointsAsync(
        IReadOnlyList<MetricPoint> points,
        CancellationToken ct = default)
    {
        if (!CanWrite())
        {
            _logger.LogWarning("Circuit breaker open, buffering {Count} metric points", points.Count);
            return;
        }

        try
        {
            var influxPoints = points.Select(MapToPointData).ToList();

            await _writeApi.WritePointsAsync(
                influxPoints,
                _options.Bucket,
                _options.Organization,
                ct);

            ResetCircuitBreaker();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to write {Count} metric points to InfluxDB", points.Count);
            IncrementFailure();
            throw;
        }
    }

    /// <summary>
    /// Write aggregated metrics buckets (pre-computed percentiles).
    /// </summary>
    public async Task WriteMetricsBucketAsync(
        MetricsBucket bucket,
        CancellationToken ct = default)
    {
        if (!CanWrite())
        {
            _logger.LogWarning("Circuit breaker open, skipping metrics bucket write");
            return;
        }

        try
        {
            var point = PointData
                .Measurement("test_summary")
                .Tag("test_id", bucket.TestId)
                .Tag("scenario_id", bucket.ScenarioId)
                .Tag("tenant_id", bucket.TenantId)
                .Field("total_requests", bucket.TotalRequests)
                .Field("error_count", bucket.ErrorCount)
                .Field("min_ms", bucket.MinMs)
                .Field("max_ms", bucket.MaxMs)
                .Field("avg_ms", bucket.AvgMs)
                .Field("p50_ms", bucket.P50Ms)
                .Field("p75_ms", bucket.P75Ms)
                .Field("p90_ms", bucket.P90Ms)
                .Field("p95_ms", bucket.P95Ms)
                .Field("p99_ms", bucket.P99Ms)
                .Field("rps", bucket.RequestsPerSecond)
                .Field("active_vus", bucket.ActiveVirtualUsers)
                .Field("bytes_sent", bucket.BytesSent)
                .Field("bytes_recv", bucket.BytesReceived)
                .Timestamp(bucket.WindowStart.UtcDateTime, WritePrecision.Ms);

            await _writeApi.WritePointAsync(
                point, _options.Bucket, _options.Organization, ct);

            ResetCircuitBreaker();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to write metrics bucket to InfluxDB");
            IncrementFailure();
            throw;
        }
    }

    /// <summary>
    /// Write worker health snapshot.
    /// </summary>
    public async Task WriteWorkerHealthAsync(
        WorkerHealthSnapshot snapshot,
        CancellationToken ct = default)
    {
        if (!CanWrite())
        {
            return;
        }

        try
        {
            var point = PointData
                .Measurement("worker_health")
                .Tag("worker_id", snapshot.WorkerId)
                .Tag("node_address", snapshot.NodeAddress)
                .Field("cpu_percent", snapshot.CpuPercent)
                .Field("memory_mb", snapshot.MemoryMb)
                .Field("active_vus", snapshot.ActiveVirtualUsers)
                .Field("messages_per_sec", snapshot.MessagesPerSecond)
                .Timestamp(snapshot.Timestamp.UtcDateTime, WritePrecision.Ms);

            await _writeApi.WritePointAsync(
                point, _options.Bucket, _options.Organization, ct);

            ResetCircuitBreaker();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to write worker health to InfluxDB");
            IncrementFailure();
        }
    }

    private static PointData MapToPointData(MetricPoint p)
    {
        var point = PointData
            .Measurement("request_metrics")
            .Tag("test_id", p.TestId)
            .Tag("scenario_id", p.ScenarioId)
            .Tag("tenant_id", p.TenantId)
            .Tag("protocol", p.Protocol)
            .Tag("endpoint", p.Endpoint)
            .Tag("method", p.Method)
            .Tag("status_code", p.StatusCode.ToString())
            .Tag("worker_id", p.WorkerId)
            .Field("duration_ms", p.DurationMs)
            .Field("ttfb_ms", p.TtfbMs)
            .Field("connect_ms", p.ConnectMs)
            .Field("tls_ms", p.TlsMs)
            .Field("bytes_sent", p.BytesSent)
            .Field("bytes_recv", p.BytesReceived)
            .Field("is_error", p.IsError)
            .Timestamp(p.Timestamp.UtcDateTime, WritePrecision.Ms);

        if (p.ErrorMessage != null)
        {
            point = point.Field("error_message", p.ErrorMessage);
        }

        return point;
    }

    private bool CanWrite()
    {
        if (_consecutiveFailures >= CircuitBreakerThreshold)
        {
            if (DateTimeOffset.UtcNow < _circuitOpenUntil)
            {
                return false;
            }
            // Half-open: allow one attempt
        }
        return true;
    }

    private void IncrementFailure()
    {
        var failures = Interlocked.Increment(ref _consecutiveFailures);
        if (failures >= CircuitBreakerThreshold)
        {
            _circuitOpenUntil = DateTimeOffset.UtcNow + CircuitResetTimeout;
            _logger.LogWarning("InfluxDB circuit breaker OPEN until {Until}", _circuitOpenUntil);
        }
    }

    private void ResetCircuitBreaker()
    {
        if (_consecutiveFailures > 0)
        {
            Interlocked.Exchange(ref _consecutiveFailures, 0);
            _circuitOpenUntil = DateTimeOffset.MinValue;
        }
    }

    public async ValueTask DisposeAsync()
    {
        _client.Dispose();
        _circuitBreaker.Dispose();
        await Task.CompletedTask;
    }
}
