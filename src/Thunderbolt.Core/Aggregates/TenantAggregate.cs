using Thunderbolt.Core.Events;

namespace Thunderbolt.Core.Aggregates;

public sealed class TenantAggregate
{
    public string Id { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public string AdminEmail { get; private set; } = string.Empty;
    public bool IsSuspended { get; private set; }
    public string? SuspensionReason { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public int Version { get; private set; }

    public void Apply(TenantCreated e)
    {
        Id = e.TenantId;
        Name = e.Name;
        AdminEmail = e.AdminEmail;
        CreatedAt = e.OccurredAt;
        Version++;
    }

    public void Apply(TenantUpdated e)
    {
        Name = e.Name;
        Version++;
    }

    public void Apply(TenantSuspended e)
    {
        IsSuspended = true;
        SuspensionReason = e.Reason;
        Version++;
    }
}
