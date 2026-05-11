using Marten;
using Thunderbolt.Api.Contracts;
using Thunderbolt.Core.Events;
using Thunderbolt.Core.Tenancy;
using Thunderbolt.Persistence.Projections;

namespace Thunderbolt.Api.Endpoints;

public static class ScenarioEndpoints
{
    public static RouteGroupBuilder MapScenarioEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/scenarios")
            .WithTags("Scenarios")
            .RequireAuthorization();

        group.MapPost("/", CreateScenario)
            .WithName("CreateScenario")
            .Produces<ScenarioResponse>(StatusCodes.Status201Created)
            .Produces<ApiError>(StatusCodes.Status400BadRequest);

        group.MapGet("/", ListScenarios)
            .WithName("ListScenarios")
            .Produces<PagedResponse<ScenarioResponse>>();

        group.MapGet("/{scenarioId}", GetScenario)
            .WithName("GetScenario")
            .Produces<ScenarioResponse>()
            .Produces(StatusCodes.Status404NotFound);

        group.MapPut("/{scenarioId}", UpdateScenario)
            .WithName("UpdateScenario")
            .Produces<ScenarioResponse>()
            .Produces(StatusCodes.Status404NotFound);

        group.MapDelete("/{scenarioId}", DeleteScenario)
            .WithName("DeleteScenario")
            .Produces(StatusCodes.Status204NoContent);

        return group;
    }

    private static async Task<IResult> CreateScenario(
        CreateScenarioRequest request,
        ITenantContext tenantContext,
        IDocumentStore store,
        CancellationToken ct)
    {
        if (!tenantContext.IsResolved)
            return Results.BadRequest(new ApiError("TENANT_REQUIRED", "Tenant context not resolved"));

        if (string.IsNullOrWhiteSpace(request.Name))
            return Results.BadRequest(new ApiError("VALIDATION_ERROR", "Name is required"));

        var scenarioId = Guid.NewGuid().ToString("N");

        await using var session = store.LightweightSession(tenantContext.TenantId);
        session.Events.StartStream(scenarioId, new ScenarioRegistered(
            scenarioId, tenantContext.TenantId, request.Name,
            request.Protocol, request.DefinitionJson,
            DateTimeOffset.UtcNow));
        await session.SaveChangesAsync(ct);

        var response = new ScenarioResponse(
            scenarioId, request.Name, request.Protocol,
            request.DefinitionJson, DateTimeOffset.UtcNow, null);

        return Results.Created($"/api/v1/scenarios/{scenarioId}", response);
    }

    private static async Task<IResult> ListScenarios(
        ITenantContext tenantContext,
        IDocumentStore store,
        int page = 1,
        int pageSize = 20,
        CancellationToken ct = default)
    {
        if (!tenantContext.IsResolved)
            return Results.BadRequest(new ApiError("TENANT_REQUIRED", "Tenant context not resolved"));

        pageSize = Math.Clamp(pageSize, 1, 100);
        page = Math.Max(page, 1);

        await using var session = store.QuerySession(tenantContext.TenantId);

        var query = session.Query<ScenarioReadModel>()
            .Where(x => x.TenantId == tenantContext.TenantId && !x.IsDeleted);

        var totalCount = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(x => x.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var mapped = items.Select(MapToResponse).ToList();
        return Results.Ok(new PagedResponse<ScenarioResponse>(mapped, page, pageSize, totalCount));
    }

    private static async Task<IResult> GetScenario(
        string scenarioId,
        ITenantContext tenantContext,
        IDocumentStore store,
        CancellationToken ct)
    {
        if (!tenantContext.IsResolved)
            return Results.BadRequest(new ApiError("TENANT_REQUIRED", "Tenant context not resolved"));

        await using var session = store.QuerySession(tenantContext.TenantId);
        var scenario = await session.Query<ScenarioReadModel>()
            .FirstOrDefaultAsync(x => x.Id == scenarioId && !x.IsDeleted, ct);

        if (scenario is null)
            return Results.NotFound(new ApiError("NOT_FOUND", $"Scenario {scenarioId} not found"));

        return Results.Ok(MapToResponse(scenario));
    }

    private static async Task<IResult> UpdateScenario(
        string scenarioId,
        UpdateScenarioRequest request,
        ITenantContext tenantContext,
        IDocumentStore store,
        CancellationToken ct)
    {
        if (!tenantContext.IsResolved)
            return Results.BadRequest(new ApiError("TENANT_REQUIRED", "Tenant context not resolved"));

        await using var session = store.LightweightSession(tenantContext.TenantId);

        // Check existence
        var existing = await session.Events.AggregateStreamAsync<ScenarioReadModel>(scenarioId, token: ct);
        if (existing is null)
            return Results.NotFound(new ApiError("NOT_FOUND", $"Scenario {scenarioId} not found"));

        session.Events.Append(scenarioId, new ScenarioUpdated(
            scenarioId, tenantContext.TenantId, request.Name,
            request.DefinitionJson, DateTimeOffset.UtcNow));
        await session.SaveChangesAsync(ct);

        var updated = new ScenarioResponse(
            scenarioId, request.Name, existing.Protocol,
            request.DefinitionJson, existing.CreatedAt, DateTimeOffset.UtcNow);

        return Results.Ok(updated);
    }

    private static async Task<IResult> DeleteScenario(
        string scenarioId,
        ITenantContext tenantContext,
        IDocumentStore store,
        CancellationToken ct)
    {
        if (!tenantContext.IsResolved)
            return Results.BadRequest(new ApiError("TENANT_REQUIRED", "Tenant context not resolved"));

        await using var session = store.LightweightSession(tenantContext.TenantId);
        session.Events.Append(scenarioId, new ScenarioDeleted(
            scenarioId, tenantContext.TenantId, DateTimeOffset.UtcNow));
        await session.SaveChangesAsync(ct);

        return Results.NoContent();
    }

    private static ScenarioResponse MapToResponse(ScenarioReadModel s) => new(
        s.Id,
        s.Name,
        s.Protocol,
        s.DefinitionJson,
        s.CreatedAt,
        s.UpdatedAt);
}
