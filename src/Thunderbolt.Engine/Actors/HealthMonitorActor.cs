using Akka.Actor;
using Akka.Cluster;
using Akka.Cluster.Tools.PublishSubscribe;
using Akka.Event;
using Thunderbolt.Core.Messages;
using Thunderbolt.Core.Models;

namespace Thunderbolt.Engine.Actors;

/// <summary>
/// Cluster Singleton that monitors the health of all worker nodes.
/// Detects unreachable workers and triggers redistribution.
/// </summary>
public sealed class HealthMonitorActor : ReceiveActor, IWithTimers
{
    public ITimerScheduler Timers { get; set; } = null!;

    private readonly ILoggingAdapter _log = Context.GetLogger();
    private readonly Cluster _cluster;
    private readonly IActorRef _mediator;
    private readonly Dictionary<string, WorkerHealthState> _workers = new();
    private static readonly TimeSpan HeartbeatTimeout = TimeSpan.FromSeconds(15);

    private sealed class WorkerHealthState
    {
        public required string WorkerId { get; init; }
        public required string NodeAddress { get; init; }
        public DateTimeOffset LastHeartbeat { get; set; } = DateTimeOffset.UtcNow;
        public WorkerStatus Status { get; set; } = WorkerStatus.Active;
        public int ActiveVirtualUsers { get; set; }
        public double CpuPercent { get; set; }
        public long MemoryMb { get; set; }
    }

    private sealed record CheckHealthTick;

    public HealthMonitorActor()
    {
        _cluster = Cluster.Get(Context.System);
        _mediator = DistributedPubSub.Get(Context.System).Mediator;

        Receive<WorkerHeartbeat>(HandleHeartbeat);
        Receive<WorkerRegistered>(HandleWorkerRegistered);
        Receive<WorkerDeregistered>(HandleWorkerDeregistered);
        Receive<CheckHealthTick>(_ => CheckWorkerHealth());
    }

    protected override void PreStart()
    {
        _log.Info("HealthMonitorActor started");
        _mediator.Tell(new Subscribe("worker-health", Self));
        _mediator.Tell(new Subscribe("worker-registration", Self));
        Timers.StartPeriodicTimer("health-check", new CheckHealthTick(), TimeSpan.FromSeconds(5));
    }

    private void HandleHeartbeat(WorkerHeartbeat hb)
    {
        if (_workers.TryGetValue(hb.WorkerId, out var state))
        {
            state.LastHeartbeat = DateTimeOffset.UtcNow;
            state.ActiveVirtualUsers = hb.ActiveVirtualUsers;
            state.CpuPercent = hb.CpuPercent;
            state.MemoryMb = hb.MemoryMb;
            state.Status = WorkerStatus.Active;
        }
    }

    private void HandleWorkerRegistered(WorkerRegistered msg)
    {
        _workers[msg.WorkerId] = new WorkerHealthState
        {
            WorkerId = msg.WorkerId,
            NodeAddress = msg.NodeAddress
        };
        _log.Info("HealthMonitor tracking worker: {0}", msg.WorkerId);
    }

    private void HandleWorkerDeregistered(WorkerDeregistered msg)
    {
        _workers.Remove(msg.WorkerId);
        _log.Info("HealthMonitor stopped tracking worker: {0}", msg.WorkerId);
    }

    private void CheckWorkerHealth()
    {
        var now = DateTimeOffset.UtcNow;
        var unreachable = _workers.Values
            .Where(w => w.Status == WorkerStatus.Active &&
                        (now - w.LastHeartbeat) > HeartbeatTimeout)
            .ToList();

        foreach (var worker in unreachable)
        {
            _log.Warning("Worker {0} at {1} is unreachable (last heartbeat: {2})",
                worker.WorkerId, worker.NodeAddress, worker.LastHeartbeat);

            worker.Status = WorkerStatus.Unreachable;

            // Notify coordinator to redistribute
            _mediator.Tell(new Publish("worker-registration",
                new WorkerDeregistered(worker.WorkerId, worker.NodeAddress, "Heartbeat timeout")));
        }

        // Remove workers that have been unreachable too long
        var dead = _workers.Values
            .Where(w => w.Status == WorkerStatus.Unreachable &&
                        (now - w.LastHeartbeat) > HeartbeatTimeout * 3)
            .Select(w => w.WorkerId)
            .ToList();

        foreach (var id in dead)
        {
            _workers.Remove(id);
        }
    }
}
