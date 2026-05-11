namespace Thunderbolt.Engine.Configuration;

/// <summary>
/// Configuration options for the Thunderbolt Akka.NET cluster.
/// </summary>
public sealed class ThunderboltClusterOptions
{
    public const string SectionName = "ThunderboltCluster";

    /// <summary>Akka system name (must be consistent across all nodes).</summary>
    public string ActorSystemName { get; set; } = "thunderbolt";

    /// <summary>Role of this node: "coordinator", "worker", or "api".</summary>
    public string Role { get; set; } = "worker";

    /// <summary>Hostname for Akka.Remote binding.</summary>
    public string Hostname { get; set; } = "0.0.0.0";

    /// <summary>Port for Akka.Remote binding (0 = auto).</summary>
    public int Port { get; set; } = 8081;

    /// <summary>Public hostname advertised to other nodes.</summary>
    public string? PublicHostname { get; set; }

    /// <summary>Seed node addresses for initial cluster formation.</summary>
    public string[] SeedNodes { get; set; } = [];

    /// <summary>Use Kubernetes API for seed node discovery.</summary>
    public bool UseKubernetesDiscovery { get; set; }

    /// <summary>Kubernetes pod label selector for discovery.</summary>
    public string KubernetesLabelSelector { get; set; } = "app=thunderbolt";

    /// <summary>Split brain resolver strategy: keep-majority, static-quorum, down-all.</summary>
    public string SplitBrainStrategy { get; set; } = "keep-majority";

    /// <summary>Time to wait before declaring a partition stable.</summary>
    public TimeSpan SplitBrainStableAfter { get; set; } = TimeSpan.FromSeconds(20);

    /// <summary>Number of shards for cluster sharding.</summary>
    public int NumberOfShards { get; set; } = 100;

    /// <summary>Whether to remember entities across rebalancing.</summary>
    public bool RememberEntities { get; set; } = true;

    /// <summary>PostgreSQL connection string for Akka.Persistence journal/snapshots.</summary>
    public string PersistenceConnectionString { get; set; } = string.Empty;
}
