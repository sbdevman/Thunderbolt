using Marten;
using Thunderbolt.Api.Contracts;
using Thunderbolt.Core.Events;
using Thunderbolt.Core.Tenancy;
using Thunderbolt.Persistence.Projections;

namespace Thunderbolt.Api.Endpoints;

public static class TenantEndpoints
{
    public static RouteGroupBuilder MapTenantEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/tenants")
            .WithTags("Tenants")
            .RequireAuthorization("Admin");

        group.MapPost("/", CreateTenant)
            .WithName("CreateTenant")
            .Produces<TenantResponse>(StatusCodes.Status201Created);

        group.MapGet("/", ListTenants)
            .WithName("ListTenants")
            .Produces<IReadOnlyList<TenantResponse>>();

        group.MapGet("/{tenantId}", GetTenant)
            .WithName("GetTenant")
            .Produces<TenantResponse>()
            .Produces(StatusCodes.Status404NotFound);

        return group;
    }

    private static async Task<IResult> CreateTenant(
        CreateTenantRequest request,
        IDocumentStore store,
        CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(request.Name))
            return Results.BadRequest(new ApiError("VALIDATION_ERROR", "Name is required"));

        if (string.IsNullOrWhiteSpace(request.AdminEmail))
            return Results.BadRequest(new ApiError("VALIDATION_ERROR", "AdminEmail is required"));

        var tenantId = Guid.NewGuid().ToString("N");

        // Tenants use the tenant's own ID as the session tenant for conjoined tenancy
        await using var session = store.LightweightSession(tenantId);
        session.Events.StartStream(tenantId, new TenantCreated(
            tenantId, request.Name, request.AdminEmail, DateTimeOffset.UtcNow));
        await session.SaveChangesAsync(ct);

        var response = new TenantResponse(
            tenantId, request.Name, request.AdminEmail, false, DateTimeOffset.UtcNow);

        return Results.Created($"/api/v1/tenants/{tenantId}", response);
    }

    private static async Task<IResult> ListTenants(
        IDocumentStore store,
        CancellationToken ct)
    {
        // Admin endpoint: query across all tenants using a non-tenanted session
        await using var session = store.QuerySession();
        var tenants = await session.Query<TenantReadModel>()
            .OrderBy(x => x.Name)
            .ToListAsync(ct);

        var mapped = tenants.Select(t => new TenantResponse(
            t.Id, t.Name, t.AdminEmail,
            t.IsSuspended, t.CreatedAt)).ToList();

        return Results.Ok(mapped);
    }

    private static async Task<IResult> GetTenant(
        string tenantId,
        IDocumentStore store,
        CancellationToken ct)
    {
        await using var session = store.QuerySession(tenantId);
        var tenant = await session.Query<TenantReadModel>()
            .FirstOrDefaultAsync(x => x.Id == tenantId, ct);

        if (tenant is null)
            return Results.NotFound(new ApiError("NOT_FOUND", $"Tenant {tenantId} not found"));

        return Results.Ok(new TenantResponse(
            tenant.Id, tenant.Name, tenant.AdminEmail,
            tenant.IsSuspended, tenant.CreatedAt));
    }
}
