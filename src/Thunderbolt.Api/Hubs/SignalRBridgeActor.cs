using Akka.Actor;
using Akka.Cluster.Tools.PublishSubscribe;
using Akka.Event;
using Microsoft.AspNetCore.SignalR;
using Thunderbolt.Api.Contracts;
using Thunderbolt.Core.Messages;
using Thunderbolt.Core.Models;

namespace Thunderbolt.Api.Hubs;

/// <summary>
/// Akka actor that bridges DistributedPubSub cluster events to SignalR.
/// Subscribes to "live-metrics", "test-progress", and "worker-registration" topics,
/// then pushes updates to grouped SignalR clients via <see cref="IHubContext{LoadTestHub}"/>.
/// </summary>
public sealed class SignalRBridgeActor : ReceiveActor
{
    private readonly ILoggingAdapter _log = Context.GetLogger();
    private readonly IHubContext<LoadTestHub> _hubContext;
    private readonly IActorRef _mediator;

    // Track active tests for status enrichment
    private readonly Dictionary<string, TestStatus> _testStatuses = new();

    // Track test start times for elapsed computation
    private readonly Dictionary<string, DateTimeOffset> _testStartTimes = new();

    // Track workers for broadcasting full state
    private readonly Dictionary<string, WorkerStatusHubMessage> _workerSnapshots = new();

    public SignalRBridgeActor(IHubContext<LoadTestHub> hubContext)
    {
        _hubContext = hubContext;
        _mediator = DistributedPubSub.Get(Context.System).Mediator;

        Receive<TestProgressUpdate>(HandleTestProgress);
        Receive<WorkerRegistered>(HandleWorkerRegistered);
        Receive<WorkerDeregistered>(HandleWorkerDeregistered);
        Receive<WorkerHeartbeat>(HandleWorkerHeartbeat);
        Receive<SubscribeAck>(_ => _log.Info("SignalR bridge subscribed to topic"));
    }

    protected override void PreStart()
    {
        _log.Info("SignalRBridgeActor starting — subscribing to cluster topics");
        _mediator.Tell(new Subscribe("live-metrics", Self));
        _mediator.Tell(new Subscribe("test-progress", Self));
        _mediator.Tell(new Subscribe("worker-registration", Self));
        _mediator.Tell(new Subscribe("worker-health", Self));
    }

    private void HandleTestProgress(TestProgressUpdate update)
    {
        // Track test start time for elapsed computation
        _testStartTimes.TryAdd(update.TestId, DateTimeOffset.UtcNow);

        // Use explicit status from coordinator when provided; otherwise infer Running
        if (update.Status.HasValue)
            _testStatuses[update.TestId] = update.Status.Value;
        else
            _testStatuses.TryAdd(update.TestId, TestStatus.Running);

        var status = _testStatuses.GetValueOrDefault(update.TestId, TestStatus.Running);
        var elapsed = DateTimeOffset.UtcNow - _testStartTimes[update.TestId];

        // Count active workers from tracked worker snapshots
        var activeWorkers = _workerSnapshots.Count(w => w.Value.Status == "Online");

        // Extract latency percentiles from the already-computed MetricsBucket
        var bucket = update.LatestBucket;
        var errorRate = update.TotalRequests > 0
            ? (double)update.TotalErrors / update.TotalRequests * 100.0
            : 0.0;

        var message = new TestProgressHubMessage(
            update.TestId,
            update.TenantId,
            status.ToString(),
            activeWorkers,
            update.ActiveVirtualUsers,
            update.TotalRequests,
            update.TotalErrors,
            update.RequestsPerSecond,
            elapsed.TotalSeconds,
            null,
            AvgMs: bucket?.AvgMs ?? 0,
            MinMs: bucket?.MinMs ?? 0,
            MaxMs: bucket?.MaxMs ?? 0,
            P50Ms: bucket?.P50Ms ?? 0,
            P75Ms: bucket?.P75Ms ?? 0,
            P90Ms: bucket?.P90Ms ?? 0,
            P95Ms: bucket?.P95Ms ?? 0,
            P99Ms: bucket?.P99Ms ?? 0,
            ErrorRate: errorRate,
            BytesSent: bucket?.BytesSent ?? 0,
            BytesReceived: bucket?.BytesReceived ?? 0);

        // Push to the specific test group and the global dashboard feed
        _ = _hubContext.Clients.Group($"test-{update.TestId}")
            .SendAsync("TestProgressUpdated", message);
        _ = _hubContext.Clients.Group("dashboard")
            .SendAsync("TestProgressUpdated", message);
    }

    private void HandleWorkerRegistered(WorkerRegistered msg)
    {
        _log.Info("SignalR bridge: worker registered {0}", msg.WorkerId);

        var snapshot = new WorkerStatusHubMessage(
            msg.WorkerId, msg.NodeAddress, "Online", 0, 0, 0);
        _workerSnapshots[msg.WorkerId] = snapshot;

        _ = _hubContext.Clients.Group("workers")
            .SendAsync("WorkerStatusUpdated", snapshot);
        _ = _hubContext.Clients.Group("dashboard")
            .SendAsync("WorkerStatusUpdated", snapshot);
    }

    private void HandleWorkerDeregistered(WorkerDeregistered msg)
    {
        _log.Info("SignalR bridge: worker deregistered {0}", msg.WorkerId);
        _workerSnapshots.Remove(msg.WorkerId);

        var snapshot = new WorkerStatusHubMessage(
            msg.WorkerId, msg.NodeAddress, "Offline", 0, 0, 0);

        _ = _hubContext.Clients.Group("workers")
            .SendAsync("WorkerStatusUpdated", snapshot);
        _ = _hubContext.Clients.Group("dashboard")
            .SendAsync("WorkerStatusUpdated", snapshot);
    }

    private void HandleWorkerHeartbeat(WorkerHeartbeat hb)
    {
        var snapshot = new WorkerStatusHubMessage(
            hb.WorkerId, hb.NodeAddress, "Online",
            hb.ActiveVirtualUsers, hb.CpuPercent, hb.MemoryMb);
        _workerSnapshots[hb.WorkerId] = snapshot;

        _ = _hubContext.Clients.Group("workers")
            .SendAsync("WorkerStatusUpdated", snapshot);
    }

    /// <summary>
    /// Call this to update the bridge's knowledge of a test's status so it can
    /// be included in progress messages. The coordinator publishes status transitions
    /// via the "test-progress" topic.
    /// </summary>
    public void UpdateTestStatus(string testId, TestStatus status)
    {
        _testStatuses[testId] = status;
    }
}

