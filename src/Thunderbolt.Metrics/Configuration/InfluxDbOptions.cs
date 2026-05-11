namespace Thunderbolt.Metrics.Configuration;

public sealed class InfluxDbOptions
{
    public const string SectionName = "InfluxDb";

    public string Url { get; set; } = "http://localhost:8086";
    public string Token { get; set; } = string.Empty;
    public string Organization { get; set; } = "thunderbolt";
    public string Bucket { get; set; } = "thunderbolt-metrics";
    public int BatchSize { get; set; } = 5000;
    public int FlushIntervalMs { get; set; } = 1000;
    public bool EnableGzip { get; set; } = true;
    public string RetentionPolicy { get; set; } = "infinite";
}
