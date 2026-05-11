using MudBlazor.Services;
using Serilog;
using Thunderbolt.Dashboard.Components;
using Thunderbolt.Dashboard.Services;

Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    builder.Host.UseSerilog((ctx, lc) => lc
        .ReadFrom.Configuration(ctx.Configuration)
        .WriteTo.Console());

    // MudBlazor
    builder.Services.AddMudServices();

    // Blazor
    builder.Services.AddRazorComponents()
        .AddInteractiveServerComponents();

    // API Client
    var apiBaseUrl = builder.Configuration["Thunderbolt:ApiBaseUrl"]
        ?? "http://localhost:5000";
    builder.Services.AddHttpClient<ThunderboltApiClient>(client =>
    {
        client.BaseAddress = new Uri(apiBaseUrl);
        client.DefaultRequestHeaders.Add("Accept", "application/json");
        client.DefaultRequestHeaders.Add("X-Tenant-Id", "dev-tenant");
    });

    // AI Agent Client (longer timeout for AI operations)
    builder.Services.AddHttpClient<ThunderboltAiClient>(client =>
    {
        client.BaseAddress = new Uri(apiBaseUrl);
        client.DefaultRequestHeaders.Add("Accept", "application/json");
        client.DefaultRequestHeaders.Add("X-Tenant-Id", "dev-tenant");
        client.Timeout = TimeSpan.FromMinutes(3);
    });

    // SignalR live updates service
    var hubUrl = $"{apiBaseUrl.TrimEnd('/')}/hubs/loadtest";
    builder.Services.AddSingleton(sp =>
        new SignalRService(hubUrl, sp.GetRequiredService<ILogger<SignalRService>>()));

    var app = builder.Build();

    if (!app.Environment.IsDevelopment())
    {
        app.UseExceptionHandler("/Error", createScopeForErrors: true);
        app.UseHsts();
    }

    app.UseHttpsRedirection();
    app.UseSerilogRequestLogging();
    app.UseAntiforgery();
    app.MapStaticAssets();
    app.MapRazorComponents<App>()
        .AddInteractiveServerRenderMode();

    Log.Information("Thunderbolt Dashboard starting");
    app.Run();
}
catch (Exception ex)
{
    Log.Fatal(ex, "Thunderbolt Dashboard terminated unexpectedly");
}
finally
{
    Log.CloseAndFlush();
}
