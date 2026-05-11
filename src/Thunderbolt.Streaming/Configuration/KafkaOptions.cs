namespace Thunderbolt.Streaming.Configuration;

public sealed class KafkaOptions
{
    public const string SectionName = "Kafka";

    public string BootstrapServers { get; set; } = "localhost:9092";
    public string GroupId { get; set; } = "thunderbolt";
    public string TestsTopic { get; set; } = "thunderbolt.tests";
    public string MetricsTopic { get; set; } = "thunderbolt.metrics";
    public string WorkersTopic { get; set; } = "thunderbolt.workers";
    public string SecurityProtocol { get; set; } = "Plaintext";
    public string? SaslMechanism { get; set; }
    public string? SaslUsername { get; set; }
    public string? SaslPassword { get; set; }
    public int MessageTimeoutMs { get; set; } = 5000;
    public int BatchSize { get; set; } = 100;
}
