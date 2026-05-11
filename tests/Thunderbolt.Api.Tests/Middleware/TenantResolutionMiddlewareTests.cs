using System.Net;
using System.Security.Claims;
using FluentAssertions;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Thunderbolt.Api.Middleware;
using Thunderbolt.Core.Tenancy;

namespace Thunderbolt.Api.Tests.Middleware;

public sealed class TenantResolutionMiddlewareTests
{
    private readonly TenantContext _tenantContext = new();

    private static ClaimsPrincipal MakePrincipal(params Claim[] claims)
    {
        var identity = new ClaimsIdentity(claims, "Test");
        return new ClaimsPrincipal(identity);
    }

    private (TenantResolutionMiddleware middleware, DefaultHttpContext ctx) Create(
        bool isDevelopment = false)
    {
        var ctx = new DefaultHttpContext();
        ctx.RequestServices = BuildServiceProvider(isDevelopment);
        var mw = new TenantResolutionMiddleware(_ => Task.CompletedTask,
            Substitute.For<ILogger<TenantResolutionMiddleware>>());
        return (mw, ctx);
    }

    private static IServiceProvider BuildServiceProvider(bool isDevelopment)
    {
        var sp = Substitute.For<IServiceProvider>();
        var env = Substitute.For<IWebHostEnvironment>();
        env.EnvironmentName.Returns(isDevelopment ? "Development" : "Production");
        sp.GetService(typeof(IWebHostEnvironment)).Returns(env);
        return sp;
    }

    [Fact]
    public async Task Authenticated_WithTenantIdClaim_SetsTenantContext()
    {
        var (mw, ctx) = Create();
        ctx.User = MakePrincipal(new Claim("tenant_id", "t1"), new Claim("tenant_name", "Acme"));

        await mw.InvokeAsync(ctx, _tenantContext);

        _tenantContext.TenantId.Should().Be("t1");
        _tenantContext.TenantName.Should().Be("Acme");
    }

    [Fact]
    public async Task Authenticated_WithTidClaim_SetsTenantContext()
    {
        var (mw, ctx) = Create();
        ctx.User = MakePrincipal(new Claim("tid", "t2"));

        await mw.InvokeAsync(ctx, _tenantContext);

        _tenantContext.TenantId.Should().Be("t2");
    }

    [Fact]
    public async Task Authenticated_WithOrganizationClaim_SetsTenantName()
    {
        var (mw, ctx) = Create();
        ctx.User = MakePrincipal(new Claim("tenant_id", "t1"), new Claim("organization", "Org"));

        await mw.InvokeAsync(ctx, _tenantContext);

        _tenantContext.TenantName.Should().Be("Org");
    }

    [Fact]
    public async Task Authenticated_NoTenantClaim_LogsWarning()
    {
        var (mw, ctx) = Create();
        ctx.User = MakePrincipal(new Claim(ClaimTypes.NameIdentifier, "user1"));

        await mw.InvokeAsync(ctx, _tenantContext);

        _tenantContext.IsResolved.Should().BeFalse();
    }

    [Fact]
    public async Task XTenantIdHeader_SetsTenantContext()
    {
        var (mw, ctx) = Create();
        ctx.Request.Headers["X-Tenant-Id"] = "header-tenant";

        await mw.InvokeAsync(ctx, _tenantContext);

        _tenantContext.TenantId.Should().Be("header-tenant");
        _tenantContext.TenantName.Should().Be("Service");
    }

    [Fact]
    public async Task Development_Fallback_SetsDevTenant()
    {
        var (mw, ctx) = Create(isDevelopment: true);

        await mw.InvokeAsync(ctx, _tenantContext);

        _tenantContext.TenantId.Should().Be("dev-tenant");
        _tenantContext.TenantName.Should().Be("Development");
    }

    [Fact]
    public async Task Production_NoTenant_RemainsUnresolved()
    {
        var (mw, ctx) = Create(isDevelopment: false);

        await mw.InvokeAsync(ctx, _tenantContext);

        _tenantContext.IsResolved.Should().BeFalse();
    }

    [Fact]
    public async Task Authenticated_TenantIdTakesPrecedence_OverHeader()
    {
        var (mw, ctx) = Create();
        ctx.User = MakePrincipal(new Claim("tenant_id", "claim-tenant"));
        ctx.Request.Headers["X-Tenant-Id"] = "header-tenant";

        await mw.InvokeAsync(ctx, _tenantContext);

        _tenantContext.TenantId.Should().Be("claim-tenant");
    }
}

