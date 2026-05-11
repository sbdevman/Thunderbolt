using Akka.Actor;
using Akka.Cluster;
using Akka.Cluster.Sharding;
using Akka.Cluster.Tools.PublishSubscribe;
using Akka.Event;
using Thunderbolt.Core.Messages;
using Thunderbolt.Core.Models;
using Thunderbolt.Scenarios.Parsing;

namespace Thunderbolt.Engine.Actors;

/// <summary>
/// Cluster Singleton actor that orchestrates all load tests.
/// Manages test lifecycle, assigns work to sharded workers, and tracks global state.
/// </summary>
public sealed class CoordinatorActor : ReceiveActor
{
    private readonly ILoggingAdapter _log = Context.GetLogger();
    private readonly Dictionary<string, TestExecutionState> _activeTests = new();
    private readonly HashSet<string> _registeredWorkers = new();
    private readonly IActorRef _mediator;
    private readonly IActorRef _workerRegion;
    private readonly Cluster _cluster;

    // ─── Internal scheduler messages ──────────────────────────
    private sealed record AutoStopExpired(string TestId);
    private sealed record PurgeCompletedTest(string TestId);

    public sealed class TestExecutionState
    {
        public required string TestId { get; init; }
        public required string ScenarioId { get; init; }
        public required string TenantId { get; init; }
        public required string ScenarioDefinitionJson { get; init; }
        public TestStatus Status { get; set; } = TestStatus.Created;
        public Dictionary<string, WorkerAssignment> Workers { get; } = new();
        public long TotalRequests { get; set; }
        public long TotalErrors { get; set; }
        public DateTimeOffset StartedAt { get; set; }
        public int TargetVirtualUsers { get; set; }
        public MetricsBucket? LatestBucket { get; set; }
        public TimeSpan? TotalDuration { get; set; }
        public ICancelable? AutoStopTimer { get; set; }
        public ICancelable? PurgeTimer { get; set; }
    }

    public sealed class WorkerAssignment
    {
        public required string WorkerId { get; init; }
        public int AssignedVirtualUsers { get; set; }
        public int ActiveVirtualUsers { get; set; }
    }

    public CoordinatorActor()
    {
        _cluster = Cluster.Get(Context.System);
        _mediator = DistributedPubSub.Get(Context.System).Mediator;
        _workerRegion = ClusterSharding.Get(Context.System).ShardRegion("worker-region");

        Receive<StartLoadTestCommand>(HandleStartLoadTest);
        Receive<StopLoadTestCommand>(HandleStopLoadTest);
        Receive<CancelLoadTestCommand>(HandleCancelLoadTest);
        Receive<GetTestStatusQuery>(HandleGetTestStatus);
        Receive<WorkerRegistered>(HandleWorkerRegistered);
        Receive<WorkerDeregistered>(HandleWorkerDeregistered);
        Receive<WorkerHeartbeat>(HandleWorkerHeartbeat);
        Receive<TestProgressUpdate>(HandleTestProgress);
        Receive<CommandAck>(HandleCommandAck);
        Receive<AutoStopExpired>(HandleAutoStopExpired);
        Receive<PurgeCompletedTest>(HandlePurgeCompletedTest);
    }

    protected override void PreStart()
    {
        _log.Info("CoordinatorActor started on {0}", _cluster.SelfAddress);
        _mediator.Tell(new Subscribe("worker-registration", Self));
        _mediator.Tell(new Subscribe("worker-health", Self));
        _mediator.Tell(new Subscribe("coordinator-metrics", Self));
    }

    protected override void PostStop()
    {
        _log.Info("CoordinatorActor stopping on {0}", _cluster.SelfAddress);
    }

    private void HandleStartLoadTest(StartLoadTestCommand cmd)
    {
        if (_activeTests.ContainsKey(cmd.TestId))
        {
            Sender.Tell(CommandAck.Fail(cmd.TestId, "Test already exists"));
            return;
        }

        _log.Info("Starting load test {0} for scenario {1} tenant {2}",
            cmd.TestId, cmd.ScenarioId, cmd.TenantId);

        var state = new TestExecutionState
        {
            TestId = cmd.TestId,
            ScenarioId = cmd.ScenarioId,
            TenantId = cmd.TenantId,
            ScenarioDefinitionJson = cmd.ScenarioDefinitionJson,
            StartedAt = DateTimeOffset.UtcNow
        };

        _activeTests[cmd.TestId] = state;

        // Distribute work across available workers
        var availableWorkers = _registeredWorkers.ToList();
        if (availableWorkers.Count == 0)
        {
            _log.Warning("No workers available for test {0}", cmd.TestId);
            state.Status = TestStatus.Failed;
            Sender.Tell(CommandAck.Fail(cmd.TestId, "No workers available"));
            return;
        }

        state.Status = TestStatus.Initializing;

        // Parse scenario to extract load profile duration and VU count
        var targetVUs = 100; // Default fallback
        TimeSpan? totalDuration = null;
        try
        {
            var parser = new ScenarioParser();
            var scenarioDef = parser.ParseJson(cmd.ScenarioDefinitionJson);
            var profile = ScenarioParser.BuildLoadProfile(scenarioDef.LoadProfile);
            totalDuration = profile.TotalDuration;
            state.TotalDuration = totalDuration;

            // Use load profile's initial VU count instead of hardcoded 100
            var profileVUs = profile.GetTargetUserCount(TimeSpan.Zero);
            if (profileVUs > 0)
                targetVUs = profileVUs;
        }
        catch (Exception ex)
        {
            _log.Warning(ex, "Could not parse load profile for test {0}, using defaults", cmd.TestId);
        }

        // Evenly distribute VUs across workers
        var vusPerWorker = targetVUs / availableWorkers.Count;
        var remainder = targetVUs % availableWorkers.Count;
        state.TargetVirtualUsers = targetVUs;

        for (var i = 0; i < availableWorkers.Count; i++)
        {
            var workerId = availableWorkers[i];
            var vus = vusPerWorker + (i < remainder ? 1 : 0);

            var assignment = new WorkerAssignment
            {
                WorkerId = workerId,
                AssignedVirtualUsers = vus
            };
            state.Workers[workerId] = assignment;

            _workerRegion.Tell(new AssignWorkCommand(
                cmd.TestId, workerId, cmd.TenantId,
                cmd.ScenarioId, cmd.ScenarioDefinitionJson, vus));
        }

        state.Status = TestStatus.Running;

        // Schedule auto-stop when the load profile duration expires
        if (totalDuration.HasValue && totalDuration.Value > TimeSpan.Zero)
        {
            _log.Info("Test {0} will auto-stop after {1}", cmd.TestId, totalDuration.Value);
            state.AutoStopTimer = Context.System.Scheduler.ScheduleTellOnceCancelable(
                totalDuration.Value, Self, new AutoStopExpired(cmd.TestId), Self);
        }

        // Publish test started event to cluster
        _mediator.Tell(new Publish("test-progress", new TestProgressUpdate(
            cmd.TestId, cmd.TenantId, 0, 0, 0, 0, null)));

        Sender.Tell(CommandAck.Ok(cmd.TestId));
    }

    private void HandleAutoStopExpired(AutoStopExpired msg)
    {
        if (!_activeTests.TryGetValue(msg.TestId, out var state))
            return;

        if (state.Status is not (TestStatus.Running or TestStatus.Initializing))
            return;

        _log.Info("Auto-stopping test {0} — duration {1} expired", msg.TestId, state.TotalDuration);
        StopTestInternal(state, "auto-duration");
    }

    private void HandleStopLoadTest(StopLoadTestCommand cmd)
    {
        if (!_activeTests.TryGetValue(cmd.TestId, out var state))
        {
            Sender.Tell(CommandAck.Fail(cmd.TestId, "Test not found"));
            return;
        }

        _log.Info("Stopping load test {0}", cmd.TestId);
        StopTestInternal(state, cmd.StoppedBy);
        Sender.Tell(CommandAck.Ok(cmd.TestId));
    }

    /// <summary>
    /// Shared stop logic used by both manual stop and auto-stop timer.
    /// Preserves the last-known metrics snapshot in the final progress update.
    /// </summary>
    private void StopTestInternal(TestExecutionState state, string stoppedBy)
    {
        // Cancel auto-stop timer if still pending (manual stop before duration)
        state.AutoStopTimer?.Cancel();
        state.AutoStopTimer = null;

        state.Status = TestStatus.Stopping;

        foreach (var assignment in state.Workers.Values)
        {
            _workerRegion.Tell(new StopWorkCommand(state.TestId, assignment.WorkerId, state.TenantId));
        }

        // Publish final status with the LAST KNOWN metrics snapshot (not null/zeros)
        // so the dashboard preserves the final state of the test.
        var lastRps = state.LatestBucket?.RequestsPerSecond ?? 0;

        _mediator.Tell(new Publish("test-progress", new TestProgressUpdate(
            state.TestId, state.TenantId,
            state.Workers.Values.Sum(w => w.ActiveVirtualUsers),
            state.TotalRequests, state.TotalErrors,
            lastRps,
            state.LatestBucket,
            Status: TestStatus.Stopping)));

        // Don't remove immediately — keep in _activeTests for a grace period
        // so GetTestStatusQuery can still serve correct data to the API/dashboard.
        // Schedule purge after 15 seconds.
        state.PurgeTimer = Context.System.Scheduler.ScheduleTellOnceCancelable(
            TimeSpan.FromSeconds(15), Self,
            new PurgeCompletedTest(state.TestId), Self);
    }

    private void HandlePurgeCompletedTest(PurgeCompletedTest msg)
    {
        if (_activeTests.TryGetValue(msg.TestId, out var state))
        {
            _log.Debug("Purging completed test {0} from active tracking", msg.TestId);
            state.AutoStopTimer?.Cancel();
            state.PurgeTimer?.Cancel();
            _activeTests.Remove(msg.TestId);
        }
    }

    private void HandleCancelLoadTest(CancelLoadTestCommand cmd)
    {
        if (!_activeTests.TryGetValue(cmd.TestId, out var state))
        {
            Sender.Tell(CommandAck.Fail(cmd.TestId, "Test not found"));
            return;
        }

        _log.Info("Cancelling load test {0} by {1}", cmd.TestId, cmd.CancelledBy);
        state.AutoStopTimer?.Cancel();
        state.AutoStopTimer = null;
        state.Status = TestStatus.Cancelled;

        foreach (var assignment in state.Workers.Values)
        {
            _workerRegion.Tell(new StopWorkCommand(cmd.TestId, assignment.WorkerId, cmd.TenantId));
        }

        _activeTests.Remove(cmd.TestId);
        Sender.Tell(CommandAck.Ok(cmd.TestId));
    }

    private void HandleGetTestStatus(GetTestStatusQuery query)
    {
        if (!_activeTests.TryGetValue(query.TestId, out var state))
        {
            Sender.Tell(new TestStatusResponse(
                query.TestId, TestStatus.Completed, 0, 0, 0, 0, null, null));
            return;
        }

        var activeWorkers = state.Workers.Count;
        var activeVUs = state.Workers.Values.Sum(w => w.ActiveVirtualUsers);
        var elapsed = DateTimeOffset.UtcNow - state.StartedAt;

        Sender.Tell(new TestStatusResponse(
            state.TestId, state.Status, activeWorkers, activeVUs,
            state.TotalRequests, state.TotalErrors, elapsed, state.LatestBucket));
    }

    private void HandleWorkerRegistered(WorkerRegistered msg)
    {
        _log.Info("Worker registered: {0} at {1}", msg.WorkerId, msg.NodeAddress);
        _registeredWorkers.Add(msg.WorkerId);
    }

    private void HandleWorkerDeregistered(WorkerDeregistered msg)
    {
        _log.Info("Worker deregistered: {0} reason: {1}", msg.WorkerId, msg.Reason);
        _registeredWorkers.Remove(msg.WorkerId);

        // Redistribute work from deregistered worker to remaining workers
        foreach (var test in _activeTests.Values.Where(t => t.Workers.ContainsKey(msg.WorkerId)))
        {
            var lostAssignment = test.Workers[msg.WorkerId];
            test.Workers.Remove(msg.WorkerId);

            if (test.Workers.Count > 0)
            {
                _log.Info("Redistributing {0} VUs from dead worker {1} for test {2}",
                    lostAssignment.AssignedVirtualUsers, msg.WorkerId, test.TestId);

                var redistributePerWorker = lostAssignment.AssignedVirtualUsers / test.Workers.Count;
                foreach (var remaining in test.Workers.Values)
                {
                    remaining.AssignedVirtualUsers += redistributePerWorker;
                    _workerRegion.Tell(new AssignWorkCommand(
                        test.TestId, remaining.WorkerId, test.TenantId,
                        test.ScenarioId, test.ScenarioDefinitionJson, remaining.AssignedVirtualUsers));
                }
            }
            else
            {
                _log.Error("No workers remaining for test {0}, marking as failed", test.TestId);
                test.Status = TestStatus.Failed;
            }
        }
    }

    private void HandleWorkerHeartbeat(WorkerHeartbeat hb)
    {
        // Auto-register workers discovered via heartbeat (handles race condition
        // where the one-shot registration in PreStart is missed)
        if (_registeredWorkers.Add(hb.WorkerId))
        {
            _log.Info("Worker auto-registered via heartbeat: {0} at {1}",
                hb.WorkerId, hb.NodeAddress);
        }

        foreach (var test in _activeTests.Values)
        {
            if (test.Workers.TryGetValue(hb.WorkerId, out var assignment))
            {
                assignment.ActiveVirtualUsers = hb.ActiveVirtualUsers;
            }
        }
    }

    private void HandleTestProgress(TestProgressUpdate update)
    {
        if (_activeTests.TryGetValue(update.TestId, out var state))
        {
            // Don't update metrics from progress messages once test is stopping
            if (state.Status is TestStatus.Stopping)
                return;

            state.TotalRequests = update.TotalRequests;
            state.TotalErrors = update.TotalErrors;
            state.LatestBucket = update.LatestBucket;

            // Enrich with ActiveVirtualUsers from worker heartbeats
            // (the aggregator doesn't track VU count — only the coordinator does)
            var activeVUs = state.Workers.Values.Sum(w => w.ActiveVirtualUsers);

            var enriched = update with { ActiveVirtualUsers = activeVUs };

            // Forward enriched update to dashboard subscribers
            _mediator.Tell(new Publish("live-metrics", enriched));
        }
    }

    private void HandleCommandAck(CommandAck ack)
    {
        if (!ack.Success)
        {
            _log.Warning("Command {0} failed: {1}", ack.CommandId, ack.ErrorMessage);
        }
        else
        {
            _log.Debug("Command {0} acknowledged", ack.CommandId);
        }
    }

    protected override SupervisorStrategy SupervisorStrategy()
    {
        return new OneForOneStrategy(
            maxNrOfRetries: 10,
            withinTimeRange: TimeSpan.FromMinutes(1),
            localOnlyDecider: ex => ex switch
            {
                TimeoutException => Directive.Restart,
                InvalidOperationException => Directive.Resume,
                _ => Directive.Escalate
            });
    }
}
