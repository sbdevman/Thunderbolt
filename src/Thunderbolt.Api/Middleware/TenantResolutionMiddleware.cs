using System.Security.Claims;
using Thunderbolt.Core.Tenancy;

namespace Thunderbolt.Api.Middleware;

/// <summary>
/// Resolves the tenant from the authenticated user's claims and sets the TenantContext.
/// The tenant_id claim is expected from the OpenID Connect identity provider.
/// </summary>
public sealed class TenantResolutionMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<TenantResolutionMiddleware> _logger;

    public TenantResolutionMiddleware(RequestDelegate next, ILogger<TenantResolutionMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context, TenantContext tenantContext)
    {
        if (context.User.Identity?.IsAuthenticated == true)
        {
            var tenantId = context.User.FindFirstValue("tenant_id")
                        ?? context.User.FindFirstValue("tid");

            var tenantName = context.User.FindFirstValue("tenant_name")
                          ?? context.User.FindFirstValue("organization");

            if (!string.IsNullOrEmpty(tenantId))
            {
                tenantContext.TenantId = tenantId;
                tenantContext.TenantName = tenantName ?? "Unknown";
            }
            else
            {
                _logger.LogWarning("Authenticated user {UserId} has no tenant claim",
                    context.User.FindFirstValue(ClaimTypes.NameIdentifier));
            }
        }

        // Also check X-Tenant-Id header for service-to-service calls or Dashboard
        if (!tenantContext.IsResolved &&
            context.Request.Headers.TryGetValue("X-Tenant-Id", out var headerTenantId) &&
            !string.IsNullOrEmpty(headerTenantId))
        {
            tenantContext.TenantId = headerTenantId.ToString();
            tenantContext.TenantName = "Service";
        }

        // Development fallback: always resolve a default tenant
        if (!tenantContext.IsResolved)
        {
            var env = context.RequestServices.GetService<IWebHostEnvironment>();
            if (env?.IsDevelopment() == true)
            {
                tenantContext.TenantId = "dev-tenant";
                tenantContext.TenantName = "Development";
            }
        }

        await _next(context);
    }
}
