using Akka.Actor;
using Microsoft.AspNetCore.SignalR;
using Thunderbolt.Metrics.Writers;

namespace Thunderbolt.Api.Hubs;

/// <summary>
/// Helper to create the <see cref="SignalRBridgeActor"/> and <see cref="InfluxMetricsSinkActor"/>
/// after the app is built, once both the Akka actor system and required services are available.
/// </summary>
public static class SignalRBridgeActorStartup
{
    public static void Start(IServiceProvider services)
    {
        var actorSystem = services.GetRequiredService<ActorSystem>();
        var hubContext = services.GetRequiredService<IHubContext<LoadTestHub>>();

        actorSystem.ActorOf(
            Props.Create(() => new SignalRBridgeActor(hubContext)),
            "signalr-bridge");

        // Start InfluxDB metrics sink — writes aggregated buckets to InfluxDB
        // so historical queries and dashboard past-test views have data.
        var influxWriter = services.GetRequiredService<InfluxMetricsWriter>();
        actorSystem.ActorOf(
            Props.Create(() => new InfluxMetricsSinkActor(influxWriter)),
            "influx-metrics-sink");
    }
}

