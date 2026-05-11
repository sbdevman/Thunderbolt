using Akka.Actor;
using Akka.Cluster.Tools.PublishSubscribe;
using Akka.Event;
using Thunderbolt.Core.Messages;
using Thunderbolt.Core.Models;
using Thunderbolt.Metrics.Writers;

namespace Thunderbolt.Api.Hubs;

/// <summary>
/// Akka actor that subscribes to DistributedPubSub topics and writes all available
/// metrics to InfluxDB via <see cref="InfluxMetricsWriter"/>:
/// <list type="bullet">
///   <item>"live-metrics" → aggregated <see cref="MetricsBucket"/> (percentiles, RPS, errors)</item>
///   <item>"metrics-raw"  → per-request <see cref="MetricPoint"/> (endpoint, status, TTFB, bytes)</item>
///   <item>"worker-health" → <see cref="WorkerHeartbeat"/> (CPU, memory, active VUs)</item>
/// </list>
/// </summary>
public sealed class InfluxMetricsSinkActor : ReceiveActor
{
    private readonly ILoggingAdapter _log = Context.GetLogger();
    private readonly InfluxMetricsWriter _writer;
    private readonly IActorRef _mediator;

    public InfluxMetricsSinkActor(InfluxMetricsWriter writer)
    {
        _writer = writer;
        _mediator = DistributedPubSub.Get(Context.System).Mediator;

        Receive<TestProgressUpdate>(HandleProgress);
        Receive<RawMetricPointsBatch>(HandleRawPoints);
        Receive<WorkerHeartbeat>(HandleWorkerHeartbeat);
        Receive<SubscribeAck>(_ => { });
    }

    protected override void PreStart()
    {
        _log.Info("InfluxMetricsSinkActor starting — subscribing to metrics topics");
        _mediator.Tell(new Subscribe("live-metrics", Self));
        _mediator.Tell(new Subscribe("metrics-raw", Self));
        _mediator.Tell(new Subscribe("worker-health", Self));
    }

    private void HandleProgress(TestProgressUpdate update)
    {
        var bucket = update.LatestBucket;
        if (bucket is null) return;

        _ = Task.Run(async () =>
        {
            try
            {
                await _writer.WriteMetricsBucketAsync(bucket);
            }
            catch (Exception ex)
            {
                _log.Warning("Failed to write metrics bucket for test {0}: {1}",
                    update.TestId, ex.Message);
            }
        });
    }

    private void HandleRawPoints(RawMetricPointsBatch batch)
    {
        if (batch.Points.Count == 0) return;

        _ = Task.Run(async () =>
        {
            try
            {
                await _writer.WriteMetricPointsAsync(batch.Points);
            }
            catch (Exception ex)
            {
                _log.Warning("Failed to write {0} raw metric points: {1}",
                    batch.Points.Count, ex.Message);
            }
        });
    }

    private void HandleWorkerHeartbeat(WorkerHeartbeat hb)
    {
        var snapshot = new WorkerHealthSnapshot
        {
            WorkerId = hb.WorkerId,
            NodeAddress = hb.NodeAddress,
            Timestamp = DateTimeOffset.UtcNow,
            CpuPercent = hb.CpuPercent,
            MemoryMb = hb.MemoryMb,
            ActiveVirtualUsers = hb.ActiveVirtualUsers,
            MessagesPerSecond = hb.MessagesPerSecond,
            Status = WorkerStatus.Active
        };

        _ = Task.Run(async () =>
        {
            try
            {
                await _writer.WriteWorkerHealthAsync(snapshot);
            }
            catch (Exception ex)
            {
                _log.Warning("Failed to write worker health for {0}: {1}",
                    hb.WorkerId, ex.Message);
            }
        });
    }
}

