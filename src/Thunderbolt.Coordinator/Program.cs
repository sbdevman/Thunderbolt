using Serilog;
using Thunderbolt.Engine.Extensions;
using Thunderbolt.Metrics.Configuration;
using Thunderbolt.Metrics.Writers;
using Thunderbolt.Persistence.EventStore;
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

    // ─── Thunderbolt Engine (Akka.NET — Coordinator role) ──────
    builder.Services.AddThunderboltEngine(options =>
    {
        builder.Configuration.Bind("Thunderbolt:Cluster", options);
        options.Role = "coordinator";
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

    var app = builder.Build();

    Log.Information("Thunderbolt Coordinator starting with role 'coordinator'");
    app.Run();
}
catch (Exception ex)
{
    Log.Fatal(ex, "Thunderbolt Coordinator terminated unexpectedly");
}
finally
{
    Log.CloseAndFlush();
}
