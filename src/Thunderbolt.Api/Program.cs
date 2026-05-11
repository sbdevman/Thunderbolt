using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Options;
using OpenTelemetry.Metrics;
using OpenTelemetry.Trace;
using Serilog;
using Thunderbolt.Api.Auth;
using Thunderbolt.Api.Endpoints;
using Thunderbolt.Api.Middleware;
using Thunderbolt.Core.Tenancy;
using Thunderbolt.Engine.Extensions;
using Thunderbolt.Metrics.Configuration;
using Thunderbolt.Metrics.Queries;
using Thunderbolt.Metrics.Writers;
using Thunderbolt.Persistence.EventStore;
using Thunderbolt.Streaming.Configuration;
using Thunderbolt.Streaming.Kafka;
using Thunderbolt.Agents.Extensions;
using Thunderbolt.Api.Hubs;

// ─── Serilog Bootstrap ─────────────────────────────────────────
Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    // ─── Serilog ───────────────────────────────────────────────
    builder.Host.UseSerilog((ctx, lc) => lc
        .ReadFrom.Configuration(ctx.Configuration)
        .WriteTo.Console());

    // ─── Authentication ────────────────────────────────────────
    if (builder.Environment.IsDevelopment())
    {
        // Development: bypass JWT — auto-authenticate as dev user
        builder.Services.AddAuthentication("Dev")
            .AddScheme<AuthenticationSchemeOptions, DevAuthHandler>("Dev", null);

        builder.Services.AddAuthorizationBuilder()
            .AddPolicy("Admin", policy => policy.RequireAuthenticatedUser());

        Log.Warning("Running in DEVELOPMENT mode — authentication is DISABLED");
    }
    else
    {
        builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                builder.Configuration.Bind("Authentication:JwtBearer", options);
            });

        builder.Services.AddAuthorizationBuilder()
            .AddPolicy("Admin", policy => policy.RequireClaim("role", "admin"));
    }

    // ─── Tenant Context ────────────────────────────────────────
    builder.Services.AddScoped<TenantContext>();
    builder.Services.AddScoped<ITenantContext>(sp => sp.GetRequiredService<TenantContext>());

    // ─── Marten Event Store ────────────────────────────────────
    builder.Services.AddThunderboltEventStore(options =>
    {
        options.ConnectionString = builder.Configuration.GetConnectionString("PostgreSQL")
            ?? "Host=localhost;Database=thunderbolt;Username=thunderbolt;Password=thunderbolt";
    });

    // ─── Thunderbolt Engine (Akka.NET) ─────────────────────────
    builder.Services.AddThunderboltEngine(options =>
    {
        builder.Configuration.Bind("Thunderbolt:Cluster", options);
        options.Role = "api";
    });

    // ─── InfluxDB Metrics ──────────────────────────────────────
    var influxOptions = builder.Configuration
        .GetSection("Thunderbolt:InfluxDb").Get<InfluxDbOptions>() ?? new InfluxDbOptions();
    builder.Services.AddSingleton(influxOptions);
    builder.Services.AddSingleton<InfluxMetricsWriter>();
    builder.Services.AddSingleton<InfluxMetricsQueryService>();

    // ─── Kafka Streaming ───────────────────────────────────────
    var kafkaOptions = builder.Configuration
        .GetSection("Thunderbolt:Kafka").Get<KafkaOptions>() ?? new KafkaOptions();
    builder.Services.AddSingleton(kafkaOptions);
    builder.Services.AddSingleton<KafkaEventProducer>();

    // ─── AI Agents (Semantic Kernel) ─────────────────────────────
    builder.Services.AddThunderboltAgents(builder.Configuration);

    // ─── OpenTelemetry ─────────────────────────────────────────
    builder.Services.AddOpenTelemetry()
        .WithTracing(tracing => tracing
            .AddAspNetCoreInstrumentation()
            .AddSource("Thunderbolt"))
        .WithMetrics(metrics => metrics
            .AddAspNetCoreInstrumentation()
            .AddPrometheusExporter());

    // ─── OpenAPI ───────────────────────────────────────────────
    builder.Services.AddEndpointsApiExplorer();

    // ─── CORS ──────────────────────────────────────────────────
    builder.Services.AddCors(options =>
    {
        options.AddPolicy("Dashboard", policy =>
        {
            var origins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>()
                ?? ["http://localhost:5100"];
            policy.WithOrigins(origins)
                .AllowAnyHeader()
                .AllowAnyMethod()
                .AllowCredentials();
        });
    });

    // ─── SignalR ──────────────────────────────────────────────
    builder.Services.AddSignalR();

    var app = builder.Build();

    // ─── Middleware Pipeline ────────────────────────────────────
    app.UseMiddleware<ExceptionHandlingMiddleware>();
    app.UseSerilogRequestLogging();
    app.UseCors("Dashboard");
    app.UseAuthentication();
    app.UseAuthorization();
    app.UseMiddleware<TenantResolutionMiddleware>();

    // ─── Prometheus Metrics ────────────────────────────────────
    app.MapPrometheusScrapingEndpoint();

    // ─── Map Endpoints ─────────────────────────────────────────
    app.MapHealthEndpoints();
    app.MapLoadTestEndpoints();
    app.MapScenarioEndpoints();
    app.MapMetricsEndpoints();
    app.MapTenantEndpoints();
    app.MapAiEndpoints();

    // ─── SignalR Hub ──────────────────────────────────────────
    app.MapHub<LoadTestHub>("/hubs/loadtest");

    // ─── Start SignalR Bridge Actor ───────────────────────────
    // Creates an Akka actor that subscribes to DistributedPubSub
    // and forwards cluster events to SignalR clients.
    SignalRBridgeActorStartup.Start(app.Services);

    Log.Information("Thunderbolt API starting on {Urls}", string.Join(", ",
        app.Urls.DefaultIfEmpty("http://localhost:5000")));

    app.Run();
}
catch (Exception ex)
{
    Log.Fatal(ex, "Thunderbolt API terminated unexpectedly");
}
finally
{
    Log.CloseAndFlush();
}
