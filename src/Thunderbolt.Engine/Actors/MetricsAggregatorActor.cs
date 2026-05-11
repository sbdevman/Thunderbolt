using Akka.Actor;
using Akka.Cluster.Tools.PublishSubscribe;
using Akka.Event;
using Akka.Persistence;
using Akka.Streams;
using Akka.Streams.Dsl;
using HdrHistogram;
using Thunderbolt.Core.Messages;
using Thunderbolt.Core.Models;

namespace Thunderbolt.Engine.Actors;

/// <summary>
/// Persistent actor that aggregates metrics from all workers.
/// Uses HdrHistogram for accurate percentile computation.
/// Flushes aggregated metrics in batches via Akka.Streams to external sinks (InfluxDB).
/// </summary>
public sealed class MetricsAggregatorActor : ReceivePersistentActor, IWithTimers
{
    public ITimerScheduler Timers { get; set; } = null!;

    public override string PersistenceId => "metrics-aggregator";

    private readonly ILoggingAdapter _log = Context.GetLogger();
    private readonly IActorRef _mediator;
    private readonly Dictionary<string, TestMetricsState> _testMetrics = new();
    private readonly List<MetricPoint> _pendingFlush = new();
    private const int MaxBatchSize = 5000;

    private sealed class TestMetricsState
    {
        public LongHistogram Histogram { get; } = new(TimeSpan.FromMinutes(5).Ticks, 3);
        public long TotalRequests { get; set; }
        public long TotalErrors { get; set; }
        public long BytesSent { get; set; }
        public long BytesReceived { get; set; }
        public DateTimeOffset WindowStart { get; set; } = DateTimeOffset.UtcNow;
    }

    private sealed record FlushTick;

    // Persisted events for recovery
    public sealed record MetricsBatchPersisted(
        string TestId,
        long RequestsDelta,
        long ErrorsDelta,
        DateTimeOffset Timestamp);

    public MetricsAggregatorActor()
    {
        _mediator = DistributedPubSub.Get(Context.System).Mediator;
        _mediator.Tell(new Subscribe("metrics-collect", Self));

        // Commands
        Command<ReportMetricCommand>(HandleMetric);
        Command<ReportMetricsBatchCommand>(HandleMetricsBatch);
        Command<FlushTick>(_ => FlushMetrics());
        Command<FlushMetricsCommand>(_ => FlushMetrics());

        // Recovery
        Recover<MetricsBatchPersisted>(HandleRecovery);
        Recover<SnapshotOffer>(offer =>
        {
            if (offer.Snapshot is Dictionary<string, (long requests, long errors)> snapshot)
            {
                foreach (var (testId, (requests, errors)) in snapshot)
                {
                    var state = GetOrCreateState(testId);
                    state.TotalRequests = requests;
                    state.TotalErrors = errors;
                }
            }
        });
    }

    protected override void PreStart()
    {
        _log.Info("MetricsAggregatorActor started");
        Timers.StartPeriodicTimer("flush", new FlushTick(), TimeSpan.FromSeconds(1));
    }

    /// <summary>
    /// On persistence failure, log the error and continue processing
    /// (don't stop the actor — metrics are more important than persistence).
    /// </summary>
    protected override void OnPersistFailure(Exception cause, object @event, long sequenceNr)
    {
        _log.Warning("Persistence failure for seq {0}, continuing: {1}", sequenceNr, cause.Message);
        // Don't call base — base will stop the actor
    }

    protected override void OnPersistRejected(Exception cause, object @event, long sequenceNr)
    {
        _log.Warning("Persistence rejected for seq {0}, continuing: {1}", sequenceNr, cause.Message);
        // Don't call base — base will stop the actor
    }

    protected override void OnRecoveryFailure(Exception reason, object? message = null)
    {
        _log.Warning("Recovery failure, starting fresh: {0}", reason.Message);
        // Don't call base — base will stop the actor. Just start with empty state.
    }

    private void HandleMetric(ReportMetricCommand cmd)
    {
        var point = cmd.Point;
        var state = GetOrCreateState(point.TestId);

        // Record in histogram (convert ms to ticks for precision)
        var ticks = (long)(point.DurationMs * TimeSpan.TicksPerMillisecond);
        if (ticks > 0)
        {
            state.Histogram.RecordValue(ticks);
        }

        state.TotalRequests++;
        if (point.IsError)
        {
            state.TotalErrors++;
        }
        state.BytesSent += point.BytesSent;
        state.BytesReceived += point.BytesReceived;

        _pendingFlush.Add(point);

        // Auto-flush if batch is full
        if (_pendingFlush.Count >= MaxBatchSize)
        {
            FlushMetrics();
        }
    }

    private void HandleMetricsBatch(ReportMetricsBatchCommand cmd)
    {
        foreach (var point in cmd.Points)
        {
            HandleMetric(new ReportMetricCommand(point));
        }
    }

    private void FlushMetrics()
    {
        if (_pendingFlush.Count == 0)
        {
            return;
        }

        var now = DateTimeOffset.UtcNow;
        var pointsToFlush = _pendingFlush.ToList();
        _pendingFlush.Clear();

        // Publish raw metric points for InfluxDB persistence (per-request detail)
        _mediator.Tell(new Publish("metrics-raw", new RawMetricPointsBatch(pointsToFlush)));

        // Compute aggregated buckets per test and publish immediately
        // (no persistence needed — InfluxDB is the durable store for metrics)
        var groups = pointsToFlush.GroupBy(p => p.TestId);

        foreach (var group in groups)
        {
            var testId = group.Key;
            var state = GetOrCreateState(testId);

            var bucket = ComputeBucket(state, testId, group.First().ScenarioId,
                group.First().TenantId, now);

            // Publish aggregated metrics to coordinator so it can enrich with VU counts
            // from worker heartbeats before forwarding to the dashboard.
            _mediator.Tell(new Publish("coordinator-metrics", new TestProgressUpdate(
                testId,
                bucket.TenantId,
                0, // Active VUs — enriched by coordinator from worker heartbeats
                state.TotalRequests,
                state.TotalErrors,
                bucket.RequestsPerSecond,
                bucket)));

            // Reset histogram window
            state.Histogram.Reset();
            state.WindowStart = now;
        }
    }

    private static MetricsBucket ComputeBucket(TestMetricsState state, string testId,
        string scenarioId, string tenantId, DateTimeOffset now)
    {
        var windowSize = now - state.WindowStart;
        var hist = state.Histogram;

        return new MetricsBucket
        {
            WindowStart = state.WindowStart,
            WindowSize = windowSize,
            TestId = testId,
            ScenarioId = scenarioId,
            TenantId = tenantId,
            TotalRequests = hist.TotalCount,
            ErrorCount = state.TotalErrors,
            MinMs = TicksToMs(hist.TotalCount > 0 ? hist.GetValueAtPercentile(0) : 0),
            MaxMs = TicksToMs(hist.TotalCount > 0 ? hist.GetMaxValue() : 0),
            AvgMs = TicksToMs(hist.TotalCount > 0 ? (long)hist.GetMean() : 0),
            P50Ms = TicksToMs(hist.TotalCount > 0 ? hist.GetValueAtPercentile(50) : 0),
            P75Ms = TicksToMs(hist.TotalCount > 0 ? hist.GetValueAtPercentile(75) : 0),
            P90Ms = TicksToMs(hist.TotalCount > 0 ? hist.GetValueAtPercentile(90) : 0),
            P95Ms = TicksToMs(hist.TotalCount > 0 ? hist.GetValueAtPercentile(95) : 0),
            P99Ms = TicksToMs(hist.TotalCount > 0 ? hist.GetValueAtPercentile(99) : 0),
            RequestsPerSecond = windowSize.TotalSeconds > 0
                ? hist.TotalCount / windowSize.TotalSeconds
                : 0,
            BytesSent = state.BytesSent,
            BytesReceived = state.BytesReceived
        };
    }

    private static double TicksToMs(long ticks) =>
        ticks / (double)TimeSpan.TicksPerMillisecond;

    private TestMetricsState GetOrCreateState(string testId)
    {
        if (!_testMetrics.TryGetValue(testId, out var state))
        {
            state = new TestMetricsState();
            _testMetrics[testId] = state;
        }
        return state;
    }

    private void HandleRecovery(MetricsBatchPersisted evt)
    {
        var state = GetOrCreateState(evt.TestId);
        state.TotalRequests += evt.RequestsDelta;
        state.TotalErrors += evt.ErrorsDelta;
    }
}
