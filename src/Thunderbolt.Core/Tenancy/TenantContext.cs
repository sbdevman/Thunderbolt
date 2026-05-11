namespace Thunderbolt.Core.Tenancy;

/// <summary>
/// Provides the current tenant context, resolved from the authenticated user.
/// </summary>
public interface ITenantContext
{
    string TenantId { get; }
    string TenantName { get; }
    bool IsResolved { get; }
}

/// <summary>
/// Mutable implementation of ITenantContext, set during request processing.
/// </summary>
public sealed class TenantContext : ITenantContext
{
    public string TenantId { get; set; } = string.Empty;
    public string TenantName { get; set; } = string.Empty;
    public bool IsResolved => !string.IsNullOrEmpty(TenantId);
}
