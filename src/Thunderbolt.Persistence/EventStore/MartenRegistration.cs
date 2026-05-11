using Marten;
using Marten.Events;
using Marten.Events.Projections;
using Marten.Storage;
using Microsoft.Extensions.DependencyInjection;
using Thunderbolt.Core.Events;
using Thunderbolt.Persistence.Configuration;
using Thunderbolt.Persistence.Projections;
using Weasel.Core;

namespace Thunderbolt.Persistence.EventStore;

public static class MartenRegistration
{
    /// <summary>
    /// Registers Marten as the event store and document store with all Thunderbolt projections.
    /// </summary>
    public static IServiceCollection AddThunderboltEventStore(
        this IServiceCollection services,
        Action<MartenOptions>? configure = null)
    {
        var martenOptions = new MartenOptions();
        configure?.Invoke(martenOptions);
        services.AddSingleton(martenOptions);

        services.AddMarten(opts =>
        {
            opts.Connection(martenOptions.ConnectionString);
            opts.DatabaseSchemaName = martenOptions.SchemaName;

            if (martenOptions.AutoCreateSchemaObjects)
            {
                opts.AutoCreateSchemaObjects = AutoCreate.All;
            }

            // ─── Event Store Configuration ─────────────────────
            opts.Events.StreamIdentity = StreamIdentity.AsString;

            // Register all domain event types
            opts.Events.AddEventType<LoadTestCreated>();
            opts.Events.AddEventType<LoadTestInitializing>();
            opts.Events.AddEventType<LoadTestStarted>();
            opts.Events.AddEventType<LoadTestCompleted>();
            opts.Events.AddEventType<LoadTestFailed>();
            opts.Events.AddEventType<LoadTestCancelled>();
            opts.Events.AddEventType<LoadTestStopping>();
            opts.Events.AddEventType<ScenarioRegistered>();
            opts.Events.AddEventType<ScenarioUpdated>();
            opts.Events.AddEventType<ScenarioDeleted>();
            opts.Events.AddEventType<WorkerJoined>();
            opts.Events.AddEventType<WorkerLeft>();
            opts.Events.AddEventType<WorkerUnreachable>();
            opts.Events.AddEventType<VirtualUserSpawned>();
            opts.Events.AddEventType<VirtualUserCompleted>();
            opts.Events.AddEventType<VirtualUserFailed>();
            opts.Events.AddEventType<TenantCreated>();
            opts.Events.AddEventType<TenantUpdated>();
            opts.Events.AddEventType<TenantSuspended>();

            // ─── Inline Projections (strong consistency) ───────
            opts.Projections.Add<LoadTestSummaryProjection>(ProjectionLifecycle.Inline);
            opts.Projections.Add<ScenarioProjection>(ProjectionLifecycle.Inline);
            opts.Projections.Add<TenantProjection>(ProjectionLifecycle.Inline);

            // ─── Multi-Tenancy (conjoined: single DB, tenant column) ──
            if (martenOptions.UseConjoindTenancy)
            {
                opts.Policies.AllDocumentsAreMultiTenanted();
                opts.Events.TenancyStyle = TenancyStyle.Conjoined;
            }

            // ─── Metadata ──────────────────────────────────────
            opts.Events.MetadataConfig.CausationIdEnabled = true;
            opts.Events.MetadataConfig.CorrelationIdEnabled = true;
            opts.Events.MetadataConfig.HeadersEnabled = true;
        })
        .AddAsyncDaemon(Marten.Events.Daemon.Resiliency.DaemonMode.HotCold);

        return services;
    }
}
