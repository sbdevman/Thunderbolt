namespace Thunderbolt.Api.Endpoints;

public static class HealthEndpoints
{
    public static IEndpointRouteBuilder MapHealthEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapGet("/health", () => Results.Ok(new
        {
            Status = "Healthy",
            Timestamp = DateTimeOffset.UtcNow,
            Service = "Thunderbolt.Api"
        }))
        .WithTags("Health")
        .AllowAnonymous();

        app.MapGet("/health/ready", async (Marten.IDocumentStore store, CancellationToken ct) =>
        {
            try
            {
                // Verify Marten connectivity by opening a session
                await using var session = store.QuerySession();
                return Results.Ok(new { Status = "Ready" });
            }
            catch
            {
                return Results.StatusCode(503);
            }
        })
        .WithTags("Health")
        .AllowAnonymous();

        return app;
    }
}
