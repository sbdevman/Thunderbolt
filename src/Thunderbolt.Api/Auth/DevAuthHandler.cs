using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

namespace Thunderbolt.Api.Auth;

/// <summary>
/// Development-only authentication handler that auto-authenticates every request
/// as a dev user with admin role and default tenant.
/// This handler is ONLY registered when ASPNETCORE_ENVIRONMENT=Development.
/// </summary>
#pragma warning disable CA1812 // Internal class is instantiated via reflection
internal sealed class DevAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
#pragma warning restore CA1812
{
    public DevAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder) : base(options, logger, encoder) { }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, "dev-user"),
            new Claim(ClaimTypes.Name, "Developer"),
            new Claim(ClaimTypes.Email, "dev@thunderbolt.local"),
            new Claim("role", "admin"),
            new Claim("tenant_id", "dev-tenant"),
            new Claim("tenant_name", "Development"),
        };

        var identity = new ClaimsIdentity(claims, "Dev");
        var principal = new ClaimsPrincipal(identity);
        var ticket = new AuthenticationTicket(principal, "Dev");

        return Task.FromResult(AuthenticateResult.Success(ticket));
    }
}
