using System.Text.Json;
using Confluent.Kafka;
using Microsoft.Extensions.Logging;
using Thunderbolt.Core.Events;
using Thunderbolt.Streaming.Configuration;

namespace Thunderbolt.Streaming.Kafka;

/// <summary>
/// Produces domain events to Kafka topics, partitioned by TenantId for ordering.
/// Includes circuit breaker for fault tolerance.
/// </summary>
public sealed class KafkaEventProducer : IAsyncDisposable
{
    private readonly IProducer<string, string> _producer;
    private readonly KafkaOptions _options;
    private readonly ILogger<KafkaEventProducer> _logger;
    private readonly JsonSerializerOptions _jsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        WriteIndented = false
    };

    private int _consecutiveFailures;
    private DateTimeOffset _circuitOpenUntil = DateTimeOffset.MinValue;
    private const int CircuitThreshold = 5;
    private static readonly TimeSpan CircuitResetTimeout = TimeSpan.FromSeconds(30);

    public KafkaEventProducer(KafkaOptions options, ILogger<KafkaEventProducer> logger)
    {
        _options = options;
        _logger = logger;

        var config = new ProducerConfig
        {
            BootstrapServers = options.BootstrapServers,
            MessageTimeoutMs = options.MessageTimeoutMs,
            Acks = Acks.All,
            EnableIdempotence = true,
            MaxInFlight = 5,
            LingerMs = 5,
            BatchSize = options.BatchSize * 1024
        };

        if (!string.IsNullOrEmpty(options.SecurityProtocol) &&
            Enum.TryParse<SecurityProtocol>(options.SecurityProtocol, out var protocol))
        {
            config.SecurityProtocol = protocol;
        }

        _producer = new ProducerBuilder<string, string>(config)
            .SetErrorHandler((_, error) =>
                _logger.LogError("Kafka producer error: {Error}", error.Reason))
            .Build();
    }

    /// <summary>
    /// Publish a domain event to the appropriate Kafka topic.
    /// </summary>
    public async Task PublishAsync(IThunderboltEvent @event, CancellationToken ct = default)
    {
        if (!CanPublish())
        {
            _logger.LogWarning("Kafka circuit breaker open, dropping event {EventType}",
                @event.GetType().Name);
            return;
        }

        var topic = ResolveTopic(@event);
        var key = @event.TenantId;
        var envelope = new EventEnvelope
        {
            EventType = @event.GetType().AssemblyQualifiedName!,
            EventTypeName = @event.GetType().Name,
            Payload = JsonSerializer.Serialize((object)@event, _jsonOptions),
            OccurredAt = @event.OccurredAt,
            TenantId = @event.TenantId
        };

        var value = JsonSerializer.Serialize(envelope, _jsonOptions);

        try
        {
            var result = await _producer.ProduceAsync(topic,
                new Message<string, string> { Key = key, Value = value }, ct);

            _logger.LogDebug("Published {EventType} to {Topic}:{Partition}@{Offset}",
                @event.GetType().Name, result.Topic, result.Partition.Value, result.Offset.Value);

            ResetCircuitBreaker();
        }
        catch (ProduceException<string, string> ex)
        {
            _logger.LogError(ex, "Failed to publish {EventType} to Kafka", @event.GetType().Name);
            IncrementFailure();
            throw;
        }
    }

    /// <summary>
    /// Publish a batch of events.
    /// </summary>
    public async Task PublishBatchAsync(
        IReadOnlyList<IThunderboltEvent> events,
        CancellationToken ct = default)
    {
        foreach (var @event in events)
        {
            await PublishAsync(@event, ct);
        }

        _producer.Flush(TimeSpan.FromSeconds(5));
    }

    private string ResolveTopic(IThunderboltEvent @event) => @event switch
    {
        LoadTestCreated or LoadTestStarted or LoadTestCompleted or
        LoadTestFailed or LoadTestCancelled or LoadTestStopping or
        LoadTestInitializing => _options.TestsTopic,

        WorkerJoined or WorkerLeft or WorkerUnreachable => _options.WorkersTopic,

        MetricRecorded or MetricsBatchFlushed or
        VirtualUserSpawned or VirtualUserCompleted or
        VirtualUserFailed => _options.MetricsTopic,

        _ => _options.TestsTopic
    };

    private bool CanPublish()
    {
        if (_consecutiveFailures >= CircuitThreshold &&
            DateTimeOffset.UtcNow < _circuitOpenUntil)
        {
            return false;
        }
        return true;
    }

    private void IncrementFailure()
    {
        var failures = Interlocked.Increment(ref _consecutiveFailures);
        if (failures >= CircuitThreshold)
        {
            _circuitOpenUntil = DateTimeOffset.UtcNow + CircuitResetTimeout;
        }
    }

    private void ResetCircuitBreaker()
    {
        if (_consecutiveFailures > 0)
        {
            Interlocked.Exchange(ref _consecutiveFailures, 0);
        }
    }

    public ValueTask DisposeAsync()
    {
        _producer.Dispose();
        return ValueTask.CompletedTask;
    }
}

/// <summary>
/// Envelope wrapper for Kafka message serialization.
/// </summary>
public sealed record EventEnvelope
{
    public required string EventType { get; init; }
    public required string EventTypeName { get; init; }
    public required string Payload { get; init; }
    public required DateTimeOffset OccurredAt { get; init; }
    public required string TenantId { get; init; }
}
