using Serilog;
using Thunderbolt.Engine.Extensions;
using Thunderbolt.Metrics.Configuration;
using Thunderbolt.Metrics.Writers;
using Thunderbolt.Persistence.EventStore;
using Thunderbolt.Plugins.Loading;
using Thunderbolt.Plugins.Registry;
using Thunderbolt.Protocols.Http;
using Thunderbolt.Streaming.Configuration;
using Thunderbolt.Streaming.Kafka;

Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateBootstrapLogger();

try
{
    var builder = Host.CreateApplicationBuilder(args);

    builder.Services.AddSerilog((_, lc) => lc
        .ReadFrom.Configuration(builder.Configuration)
        .WriteTo.Console());

    // ─── Thunderbolt Engine (Akka.NET — Worker role) ───────────
    builder.Services.AddThunderboltEngine(options =>
    {
        builder.Configuration.Bind("Thunderbolt:Cluster", options);
        options.Role = "worker";
    });

    // ─── Marten Event Store ────────────────────────────────────
    builder.Services.AddThunderboltEventStore(options =>
    {
        options.ConnectionString = builder.Configuration.GetConnectionString("PostgreSQL")
            ?? "Host=localhost;Database=thunderbolt;Username=thunderbolt;Password=thunderbolt";
    });

    // ─── InfluxDB Metrics ──────────────────────────────────────
    var influxOptions = builder.Configuration
        .GetSection("Thunderbolt:InfluxDb").Get<InfluxDbOptions>() ?? new InfluxDbOptions();
    builder.Services.AddSingleton(influxOptions);
    builder.Services.AddSingleton<InfluxMetricsWriter>();

    // ─── Kafka Streaming ───────────────────────────────────────
    var kafkaOptions = builder.Configuration
        .GetSection("Thunderbolt:Kafka").Get<KafkaOptions>() ?? new KafkaOptions();
    builder.Services.AddSingleton(kafkaOptions);
    builder.Services.AddSingleton<KafkaEventProducer>();

    // ─── Protocol Plugins ──────────────────────────────────────
    var registry = new ProtocolRegistry(
        Microsoft.Extensions.Logging.LoggerFactory.Create(b => b.AddConsole())
            .CreateLogger<ProtocolRegistry>());
    registry.Register(new HttpProtocolPlugin());

    // Load external plugins from plugins directory
    var pluginsPath = builder.Configuration["Thunderbolt:PluginsPath"]
        ?? Path.Combine(AppContext.BaseDirectory, "plugins");
    if (Directory.Exists(pluginsPath))
    {
        var host = new PluginHost(
            Microsoft.Extensions.Logging.LoggerFactory.Create(b => b.AddConsole())
                .CreateLogger<PluginHost>());
        await host.LoadFromDirectoryAsync(pluginsPath);
        foreach (var plugin in host.Plugins.Values)
        {
            registry.Register(plugin);
            Log.Information("Loaded protocol plugin: {Protocol}", plugin.ProtocolName);
        }
    }

    builder.Services.AddSingleton(registry);

    // Register protocol handler factory so Engine actors can create handlers
    // without directly referencing protocol implementation assemblies
    builder.Services.AddSingleton<Func<string, Thunderbolt.Core.Protocols.IProtocolHandler?>>(
        _ => protocol => registry.CreateHandler(protocol));

    var app = builder.Build();

    Log.Information("Thunderbolt Worker starting with role 'worker'");
    app.Run();
}
catch (Exception ex)
{
    Log.Fatal(ex, "Thunderbolt Worker terminated unexpectedly");
}
finally
{
    Log.CloseAndFlush();
}
