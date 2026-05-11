using Thunderbolt.Core.Events;

namespace Thunderbolt.Core.Aggregates;

public sealed class ScenarioAggregate
{
    public string Id { get; private set; } = string.Empty;
    public string TenantId { get; private set; } = string.Empty;
    public string Name { get; private set; } = string.Empty;
    public string Protocol { get; private set; } = string.Empty;
    public string DefinitionJson { get; private set; } = string.Empty;
    public bool IsDeleted { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? UpdatedAt { get; private set; }
    public int Version { get; private set; }

    public void Apply(ScenarioRegistered e)
    {
        Id = e.ScenarioId;
        TenantId = e.TenantId;
        Name = e.Name;
        Protocol = e.Protocol;
        DefinitionJson = e.DefinitionJson;
        CreatedAt = e.OccurredAt;
        Version++;
    }

    public void Apply(ScenarioUpdated e)
    {
        Name = e.Name;
        DefinitionJson = e.DefinitionJson;
        UpdatedAt = e.OccurredAt;
        Version++;
    }

    public void Apply(ScenarioDeleted e)
    {
        IsDeleted = true;
        Version++;
    }
}
