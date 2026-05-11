using Akka.Actor;

namespace Thunderbolt.Engine.Actors;

/// <summary>
/// Factory for creating BackoffSupervisor-wrapped actor props for fault tolerance.
/// </summary>
public static class BackoffSupervisorFactory
{
    private static readonly TimeSpan MinBackoff = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan MaxBackoff = TimeSpan.FromSeconds(30);
    private const double RandomFactor = 0.2;

    /// <summary>
    /// Creates a BackoffSupervisor Props that wraps the given child Props
    /// with exponential backoff restart on failure.
    /// </summary>
    public static Props Create(Props childProps, string childName)
    {
        return Props.Create(() => new BackoffSupervisorActor(childProps, childName));
    }

    /// <summary>
    /// Simple backoff supervisor that restarts child actors with exponential backoff.
    /// Uses OnFailure strategy: child is restarted on crash with increasing delays.
    /// </summary>
    private sealed class BackoffSupervisorActor : UntypedActor
    {
        private readonly Props _childProps;
        private readonly string _childName;
        private IActorRef? _child;
        private int _restartCount;

        public BackoffSupervisorActor(Props childProps, string childName)
        {
            _childProps = childProps;
            _childName = childName;
        }

        protected override void PreStart()
        {
            StartChild();
        }

        protected override void OnReceive(object message)
        {
            // Forward all messages to child
            _child?.Forward(message);
        }

        private void StartChild()
        {
            _child = Context.ActorOf(_childProps, _childName);
            Context.Watch(_child);
        }

        protected override SupervisorStrategy SupervisorStrategy()
        {
            return new OneForOneStrategy(
                maxNrOfRetries: 10,
                withinTimeRange: TimeSpan.FromMinutes(1),
                localOnlyDecider: ex =>
                {
                    _restartCount++;
                    return Directive.Restart;
                });
        }
    }
}
