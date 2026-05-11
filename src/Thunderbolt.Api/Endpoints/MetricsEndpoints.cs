using Thunderbolt.Api.Contracts;
using Thunderbolt.Core.Tenancy;
using Thunderbolt.Metrics.Queries;

namespace Thunderbolt.Api.Endpoints;

public static class MetricsEndpoints
{
    public static RouteGroupBuilder MapMetricsEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/metrics")
            .WithTags("Metrics")
            .RequireAuthorization();

        group.MapGet("/tests/{testId}", GetTestMetrics)
            .WithName("GetTestMetrics")
            .Produces<object>();

        group.MapGet("/tests/{testId}/latest", GetLatestMetrics)
            .WithName("GetLatestMetrics")
            .Produces<object>();

        return group;
    }

    private static async Task<IResult> GetTestMetrics(
        string testId,
        ITenantContext tenantContext,
        InfluxMetricsQueryService queryService,
        DateTimeOffset? from,
        DateTimeOffset? to,
        CancellationToken ct)
    {
        if (!tenantContext.IsResolved)
            return Results.BadRequest(new ApiError("TENANT_REQUIRED", "Tenant context not resolved"));

        var start = from ?? DateTimeOffset.UtcNow.AddHours(-1);
        var end = to ?? DateTimeOffset.UtcNow;

        var metrics = await queryService.GetTestMetricsAsync(testId, tenantContext.TenantId, start, end, ct: ct);
        return Results.Ok(metrics);
    }

    private static async Task<IResult> GetLatestMetrics(
        string testId,
        ITenantContext tenantContext,
        InfluxMetricsQueryService queryService,
        CancellationToken ct)
    {
        if (!tenantContext.IsResolved)
            return Results.BadRequest(new ApiError("TENANT_REQUIRED", "Tenant context not resolved"));

        var metrics = await queryService.GetLatestMetricsAsync(testId, tenantContext.TenantId, ct);
        return Results.Ok(metrics);
    }
}
