using Marten;
using Marten.Events;
using Marten.Events.Daemon;
using Marten.Events.Daemon.Internals;
using Marten.Services;
using Marten.Subscriptions;
using Microsoft.Extensions.Logging;
using Thunderbolt.Core.Events;

namespace Thunderbolt.Streaming.Kafka;

/// <summary>
/// Marten async subscription that bridges domain events from the event store to Kafka.
/// Subscribes to Marten's async daemon and publishes each event to the appropriate Kafka topic.
/// </summary>
public sealed class KafkaEventSubscription : SubscriptionBase
{
    private readonly KafkaEventProducer _producer;
    private readonly ILogger<KafkaEventSubscription> _logger;

    public KafkaEventSubscription(KafkaEventProducer producer, ILogger<KafkaEventSubscription> logger)
    {
        _producer = producer;
        _logger = logger;

        SubscriptionName = "KafkaEventBridge";
        IncludeType<LoadTestCreated>();
        IncludeType<LoadTestInitializing>();
        IncludeType<LoadTestStarted>();
        IncludeType<LoadTestCompleted>();
        IncludeType<LoadTestFailed>();
        IncludeType<LoadTestCancelled>();
        IncludeType<LoadTestStopping>();
        IncludeType<ScenarioRegistered>();
        IncludeType<ScenarioUpdated>();
        IncludeType<ScenarioDeleted>();
        IncludeType<WorkerJoined>();
        IncludeType<WorkerLeft>();
        IncludeType<WorkerUnreachable>();
        IncludeType<VirtualUserSpawned>();
        IncludeType<VirtualUserCompleted>();
        IncludeType<VirtualUserFailed>();
        IncludeType<TenantCreated>();
        IncludeType<TenantUpdated>();
        IncludeType<TenantSuspended>();
    }

    public override async Task<IChangeListener> ProcessEventsAsync(
        EventRange page,
        ISubscriptionController controller,
        IDocumentOperations operations,
        CancellationToken cancellationToken)
    {
        var domainEvents = page.Events
            .Where(e => e.Data is IThunderboltEvent)
            .Select(e => (IThunderboltEvent)e.Data)
            .ToList();

        if (domainEvents.Count == 0)
        {
            return NullChangeListener.Instance;
        }

        try
        {
            await _producer.PublishBatchAsync(domainEvents, cancellationToken);
            _logger.LogDebug("Published {Count} events to Kafka (sequence {Start}-{End})",
                domainEvents.Count, page.SequenceFloor, page.SequenceCeiling);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to publish events to Kafka, will retry");
            throw; // Marten will retry with the same batch
        }

        return NullChangeListener.Instance;
    }

    private sealed class NullChangeListener : IChangeListener
    {
        public static readonly NullChangeListener Instance = new();
        public Task AfterCommitAsync(IDocumentSession session, IChangeSet commit, CancellationToken token) =>
            Task.CompletedTask;
        public Task BeforeCommitAsync(IDocumentSession session, IChangeSet commit, CancellationToken token) =>
            Task.CompletedTask;
    }
}
