using Akka.Actor;
using Akka.Cluster.Hosting;
using Akka.Cluster.Sharding;
using Akka.Hosting;
using Akka.Persistence.Sql.Hosting;
using Akka.Remote.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Thunderbolt.Core.Messages;
using Thunderbolt.Core.Protocols;
using Thunderbolt.Engine.Actors;
using Thunderbolt.Engine.Configuration;

namespace Thunderbolt.Engine.Extensions;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the Thunderbolt Akka.NET actor system with clustering, sharding,
    /// persistence, and all core actors.
    /// </summary>
    public static IServiceCollection AddThunderboltEngine(
        this IServiceCollection services,
        Action<ThunderboltClusterOptions>? configure = null)
    {
        if (configure != null)
        {
            services.Configure(configure);
        }

        services.AddAkka("thunderbolt", (builder, sp) =>
        {
            var options = sp.GetRequiredService<IOptions<ThunderboltClusterOptions>>().Value;

            // Remote
            builder.WithRemoting(
                hostname: options.Hostname,
                port: options.Port,
                publicHostname: options.PublicHostname);

            // Quarantine & transport-failure-detector tuning — prevents permanent
            // quarantine when nodes restart or experience transient network issues.
            // Also configures the Split Brain Resolver (keep-majority).
            // Increase maximum-frame-size to support large metric batches.
            builder.AddHocon(@"
                akka.remote {
                    dot-netty.tcp {
                        maximum-frame-size = 1048576
                    }
                    retry-gate-closed-for = 5s
                    transport-failure-detector {
                        heartbeat-interval = 4s
                        acceptable-heartbeat-pause = 20s
                    }
                    watch-failure-detector {
                        heartbeat-interval = 1s
                        threshold = 12.0
                        acceptable-heartbeat-pause = 10s
                        expected-response-after = 3s
                    }
                }
                akka.cluster {
                    downing-provider-class = ""Akka.Cluster.SBR.SplitBrainResolverProvider, Akka.Cluster""
                    split-brain-resolver {
                        active-strategy = keep-majority
                        stable-after = 20s
                    }
                }
            ", HoconAddMode.Prepend);

            // Cluster
            builder.WithClustering(new ClusterOptions
            {
                Roles = [options.Role],
                SeedNodes = options.SeedNodes
            });


            // Persistence (PostgreSQL)
            if (!string.IsNullOrEmpty(options.PersistenceConnectionString))
            {
                builder.WithSqlPersistence(
                    connectionString: options.PersistenceConnectionString,
                    providerName: LinqToDB.ProviderName.PostgreSQL);
            }

            // Cluster Sharding — Worker Region
            if (options.Role == "worker")
            {
                // Worker nodes: host the actual shard entities
                builder.WithShardRegion<WorkerRegionActor>(
                    typeName: "worker-region",
                    entityPropsFactory: (system, registry, resolver) =>
                    {
                        // Resolve protocol handler factory registered by the host process
                        var handlerFactory = sp.GetService<Func<string, IProtocolHandler?>>()
                            ?? (_ => null);
                        return entityId => Props.Create(() => new WorkerRegionActor(entityId, handlerFactory));
                    },
                    messageExtractor: new WorkerRegionActor.MessageExtractor(),
                    shardOptions: new ShardOptions
                    {
                        RememberEntities = options.RememberEntities,
                        Role = "worker"
                    });

                // Trigger entity creation at startup — sharded entities are lazy
                // and only spawn when a message is routed to them
                builder.WithActors((system, registry, resolver) =>
                {
                    var cluster = Akka.Cluster.Cluster.Get(system);
                    var workerRegion = ClusterSharding.Get(system).ShardRegion("worker-region");
                    var workerId = $"worker-{options.PublicHostname ?? options.Hostname}-{options.Port}";

                    // Schedule after a delay to allow cluster formation
                    system.Scheduler.Advanced.ScheduleRepeatedly(
                        TimeSpan.FromSeconds(3),
                        TimeSpan.FromSeconds(10),
                        () =>
                        {
                            if (cluster.State.Members.Count > 0)
                            {
                                workerRegion.Tell(new InitializeWorkerCommand(workerId));
                            }
                        });
                });
            }
            else
            {
                // Non-worker nodes: proxy to route messages to worker shard entities
                builder.WithShardRegionProxy<WorkerRegionActor>(
                    typeName: "worker-region",
                    roleName: "worker",
                    messageExtractor: new WorkerRegionActor.MessageExtractor());
            }

            // Cluster Singleton — Coordinator (only on coordinator role)
            if (options.Role == "coordinator")
            {
                builder.WithSingleton<CoordinatorActor>(
                    singletonName: "coordinator",
                    actorProps: Props.Create<CoordinatorActor>(),
                    options: new ClusterSingletonOptions
                    {
                        Role = "coordinator"
                    });

                builder.WithSingleton<HealthMonitorActor>(
                    singletonName: "health-monitor",
                    actorProps: Props.Create<HealthMonitorActor>(),
                    options: new ClusterSingletonOptions
                    {
                        Role = "coordinator"
                    });
            }
            else
            {
                // Non-coordinator nodes use a singleton proxy to reach the coordinator
                builder.WithSingletonProxy<CoordinatorActor>(
                    singletonName: "coordinator",
                    options: new ClusterSingletonOptions
                    {
                        Role = "coordinator"
                    });
            }

            // Metrics Aggregator (runs on all nodes, persistent)
            // Use a supervisor strategy that restarts on failure to keep metrics flowing
            builder.WithActors((system, registry, resolver) =>
            {
                var aggregator = system.ActorOf(
                    Props.Create<MetricsAggregatorActor>()
                        .WithSupervisorStrategy(new OneForOneStrategy(
                            maxNrOfRetries: 10,
                            withinTimeRange: TimeSpan.FromMinutes(1),
                            localOnlyDecider: ex => Directive.Restart)),
                    "metrics-aggregator");
                registry.Register<MetricsAggregatorActor>(aggregator);
            });
        });

        return services;
    }
}
