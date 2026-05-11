using System.Diagnostics;
using Akka.Actor;
using Akka.Cluster.Sharding;
using Akka.Cluster.Tools.PublishSubscribe;
using Akka.Event;
using Thunderbolt.Core.Messages;
using Thunderbolt.Core.Models;
using Thunderbolt.Core.Protocols;
using Thunderbolt.Scenarios.Parsing;

namespace Thunderbolt.Engine.Actors;

/// <summary>
/// Sharded actor that manages a pool of VirtualUserActors on a single worker node.
/// Sharding key is WorkerId, ensuring each worker node manages its own pool.
/// </summary>
public sealed class WorkerRegionActor : ReceiveActor, IWithTimers
{
    public ITimerScheduler Timers { get; set; } = null!;

    private readonly ILoggingAdapter _log = Context.GetLogger();
    private readonly string _workerId;
    private readonly Dictionary<string, TestWorkerState> _activeTests = new();
    private readonly IActorRef _mediator;
    private readonly Func<string, IProtocolHandler?> _handlerFactory;

    // ─── CPU tracking ─────────────────────────────────────────
    private readonly Process _process = Process.GetCurrentProcess();
    private TimeSpan _lastCpuTime = TimeSpan.Zero;
    private DateTimeOffset _lastCpuSample = DateTimeOffset.UtcNow;

    private sealed class TestWorkerState
    {
        public required string TestId { get; init; }
        public required string TenantId { get; init; }
        public required string ScenarioDefinitionJson { get; init; }
        public IProtocolHandler? ProtocolHandler { get; set; }
        public Dictionary<string, IActorRef> VirtualUsers { get; } = new();
        public int TargetVirtualUsers { get; set; }
        public long RequestCount { get; set; }
        public long ErrorCount { get; set; }
    }

    private sealed record HeartbeatTick;
    private sealed record CleanupStoppedTest(string TestId);

    public WorkerRegionActor(string workerId, Func<string, IProtocolHandler?> handlerFactory)
    {
        _workerId = workerId;
        _handlerFactory = handlerFactory;
        _mediator = DistributedPubSub.Get(Context.System).Mediator;

        Receive<AssignWorkCommand>(HandleAssignWork);
        Receive<StopWorkCommand>(HandleStopWork);
        Receive<ReportMetricCommand>(HandleReportMetric);
        Receive<InitializeWorkerCommand>(_ =>
            _log.Info("WorkerRegionActor initialized: {0}", _workerId));
        Receive<HeartbeatTick>(_ => SendHeartbeat());
        Receive<Terminated>(HandleChildTerminated);
        Receive<CleanupStoppedTest>(HandleCleanupStoppedTest);
    }

    protected override void PreStart()
    {
        _log.Info("WorkerRegionActor started: {0}", _workerId);
        Timers.StartPeriodicTimer("heartbeat", new HeartbeatTick(), TimeSpan.FromSeconds(5));

        // Register with coordinator
        _mediator.Tell(new Publish("worker-registration",
            new WorkerRegistered(_workerId, Context.Self.Path.ToString())));
    }

    protected override void PostStop()
    {
        _log.Info("WorkerRegionActor stopping: {0}", _workerId);
        _mediator.Tell(new Publish("worker-registration",
            new WorkerDeregistered(_workerId, Context.Self.Path.ToString(), "Stopped")));
    }

    private void HandleAssignWork(AssignWorkCommand cmd)
    {
        _log.Info("Worker {0} assigned {1} VUs for test {2}",
            _workerId, cmd.VirtualUserCount, cmd.TestId);

        if (!_activeTests.TryGetValue(cmd.TestId, out var state))
        {
            state = new TestWorkerState
            {
                TestId = cmd.TestId,
                TenantId = cmd.TenantId,
                ScenarioDefinitionJson = cmd.ScenarioDefinitionJson
            };
            _activeTests[cmd.TestId] = state;

            // Create and initialise protocol handler for this test
            try
            {
                var parser = new ScenarioParser();
                var scenarioDef = parser.ParseJson(cmd.ScenarioDefinitionJson);
                var protocolName = scenarioDef.Protocol ?? "http";

                var handler = _handlerFactory(protocolName);
                if (handler == null)
                {
                    _log.Error("No protocol handler found for '{0}', test {1}", protocolName, cmd.TestId);
                    Sender.Tell(CommandAck.Fail(cmd.TestId, $"No protocol handler for '{protocolName}'"));
                    return;
                }

                // Initialise handler (connection pool, HTTP client etc.)
                handler.InitializeAsync(new ProtocolConfiguration
                {
                    ProtocolType = protocolName.Equals("http", StringComparison.OrdinalIgnoreCase)
                        ? ProtocolType.Http : ProtocolType.Custom,
                    MaxConcurrentConnections = Math.Max(cmd.VirtualUserCount * 2, 100),
                    DefaultTimeout = TimeSpan.FromSeconds(30),
                    ValidateCertificates = false // load-testing targets may use self-signed certs
                }).GetAwaiter().GetResult();

                state.ProtocolHandler = handler;
                _log.Info("Protocol handler '{0}' initialised for test {1}", protocolName, cmd.TestId);
            }
            catch (Exception ex)
            {
                _log.Error(ex, "Failed to initialise protocol handler for test {0}", cmd.TestId);
                Sender.Tell(CommandAck.Fail(cmd.TestId, $"Protocol handler init failed: {ex.Message}"));
                return;
            }
        }

        state.TargetVirtualUsers = cmd.VirtualUserCount;

        // Scale up to target (spawn new VUs)
        var currentCount = state.VirtualUsers.Count;
        var toSpawn = cmd.VirtualUserCount - currentCount;

        for (var i = 0; i < toSpawn; i++)
        {
            var vuId = $"{cmd.TestId}-{_workerId}-vu-{currentCount + i}";
            var self = Self; // capture for closure
            var handler = state.ProtocolHandler!;
            var scenarioJson = state.ScenarioDefinitionJson;
            var vuProps = Props.Create(() => new VirtualUserActor(
                vuId, cmd.TestId, _workerId, cmd.TenantId, cmd.ScenarioId, self,
                handler, scenarioJson));
            var vuRef = Context.ActorOf(
                BackoffSupervisorFactory.Create(vuProps, vuId), vuId);

            state.VirtualUsers[vuId] = vuRef;
            Context.Watch(vuRef);
        }

        // Scale down if current > target
        if (toSpawn < 0)
        {
            var toRemove = state.VirtualUsers.Take(Math.Abs(toSpawn)).ToList();
            foreach (var (vuId, vuRef) in toRemove)
            {
                vuRef.Tell(new StopVirtualUserCommand(vuId));
                state.VirtualUsers.Remove(vuId);
            }
        }

        Sender.Tell(CommandAck.Ok(cmd.TestId));
    }

    private void HandleStopWork(StopWorkCommand cmd)
    {
        if (!_activeTests.TryGetValue(cmd.TestId, out var state))
        {
            return;
        }

        _log.Info("Stopping all VUs for test {0} on worker {1}", cmd.TestId, _workerId);

        // Tell all VUs to stop — they will finish their current iteration
        // and then self-terminate (checking _stopping flag)
        foreach (var (vuId, vuRef) in state.VirtualUsers)
        {
            vuRef.Tell(new StopVirtualUserCommand(vuId));
        }

        // Do NOT clear VU refs or dispose handler immediately.
        // Schedule a delayed cleanup to give in-flight requests time to complete.
        // VUs check _stopping at the top of ExecuteStepAsync and will Context.Stop(Self)
        // after their current request finishes.
        Timers.StartSingleTimer(
            $"cleanup-{cmd.TestId}",
            new CleanupStoppedTest(cmd.TestId),
            TimeSpan.FromSeconds(5));
    }

    private void HandleCleanupStoppedTest(CleanupStoppedTest msg)
    {
        if (!_activeTests.TryGetValue(msg.TestId, out var state))
        {
            return;
        }

        _log.Info("Cleanup: disposing resources for test {0} on worker {1}", msg.TestId, _workerId);

        // Force-stop any VUs still alive after the grace period
        foreach (var (_, vuRef) in state.VirtualUsers)
        {
            Context.Stop(vuRef);
        }

        state.VirtualUsers.Clear();

        // Now safe to dispose the protocol handler — no more in-flight requests
        if (state.ProtocolHandler != null)
        {
            try { state.ProtocolHandler.DisposeAsync().AsTask().GetAwaiter().GetResult(); }
            catch (Exception ex) { _log.Warning(ex, "Error disposing protocol handler for test {0}", msg.TestId); }
        }

        _activeTests.Remove(msg.TestId);
    }

    private void HandleReportMetric(ReportMetricCommand cmd)
    {
        // Forward metrics to the aggregator via pub-sub
        if (_activeTests.TryGetValue(cmd.Point.TestId, out var state))
        {
            state.RequestCount++;
            if (cmd.Point.IsError)
            {
                state.ErrorCount++;
            }
        }

        _mediator.Tell(new Publish("metrics-collect", cmd));
    }

    private void HandleChildTerminated(Terminated msg)
    {
        var actorName = msg.ActorRef.Path.Name;
        foreach (var state in _activeTests.Values)
        {
            if (state.VirtualUsers.Remove(actorName))
            {
                _log.Debug("VirtualUser {0} terminated in test {1}", actorName, state.TestId);
                break;
            }
        }
    }

    private void SendHeartbeat()
    {
        var totalVUs = _activeTests.Values.Sum(t => t.VirtualUsers.Count);
        var totalRequests = _activeTests.Values.Sum(t => t.RequestCount);

        // Compute CPU % from process CPU time delta since last heartbeat
        double cpuPercent = 0;
        try
        {
            _process.Refresh();
            var now = DateTimeOffset.UtcNow;
            var currentCpuTime = _process.TotalProcessorTime;
            var wallElapsed = (now - _lastCpuSample).TotalMilliseconds;

            if (wallElapsed > 0 && _lastCpuTime > TimeSpan.Zero)
            {
                var cpuUsedMs = (currentCpuTime - _lastCpuTime).TotalMilliseconds;
                cpuPercent = Math.Round(cpuUsedMs / (wallElapsed * Environment.ProcessorCount) * 100.0, 1);
                cpuPercent = Math.Clamp(cpuPercent, 0, 100);
            }

            _lastCpuTime = currentCpuTime;
            _lastCpuSample = now;
        }
        catch
        {
            // Non-critical — will report 0
        }

        // Memory: process working set in MB
        long memoryMb = 0;
        try
        {
            memoryMb = _process.WorkingSet64 / (1024 * 1024);
        }
        catch
        {
            // Non-critical
        }

        _mediator.Tell(new Publish("worker-health", new WorkerHeartbeat(
            _workerId,
            Context.Self.Path.ToString(),
            totalVUs,
            cpuPercent,
            memoryMb,
            totalRequests)));
    }

    protected override SupervisorStrategy SupervisorStrategy()
    {
        return new OneForOneStrategy(
            maxNrOfRetries: 5,
            withinTimeRange: TimeSpan.FromMinutes(1),
            localOnlyDecider: ex => ex switch
            {
                TimeoutException => Directive.Restart,
                OperationCanceledException => Directive.Stop,
                _ => Directive.Restart
            });
    }

    /// <summary>
    /// Message extractor for Cluster Sharding. Routes messages by WorkerId.
    /// </summary>
    public sealed class MessageExtractor : HashCodeMessageExtractor
    {
        public MessageExtractor() : base(maxNumberOfShards: 100) { }

        public override string EntityId(object message) => message switch
        {
            InitializeWorkerCommand cmd => cmd.WorkerId,
            AssignWorkCommand cmd => cmd.WorkerId,
            StopWorkCommand cmd => cmd.WorkerId,
            WorkerHeartbeat hb => hb.WorkerId,
            _ => throw new ArgumentException($"Unknown message type: {message.GetType()}")
        };
    }
}
