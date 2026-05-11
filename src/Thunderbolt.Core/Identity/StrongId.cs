namespace Thunderbolt.Core.Identity;

/// <summary>
/// Base record for strongly-typed identifiers backed by a Guid.
/// </summary>
public abstract record StrongId(Guid Value)
{
    public static implicit operator Guid(StrongId id) => id.Value;
    public override string ToString() => Value.ToString("N");
}

public sealed record TestId(Guid Value) : StrongId(Value)
{
    public static TestId New() => new(Guid.NewGuid());
    public static TestId From(Guid value) => new(value);
    public static TestId From(string value) => new(Guid.Parse(value));
}

public sealed record ScenarioId(Guid Value) : StrongId(Value)
{
    public static ScenarioId New() => new(Guid.NewGuid());
    public static ScenarioId From(Guid value) => new(value);
}

public sealed record TenantId(Guid Value) : StrongId(Value)
{
    public static TenantId New() => new(Guid.NewGuid());
    public static TenantId From(Guid value) => new(value);
    public static TenantId From(string value) => new(Guid.Parse(value));
}

public sealed record WorkerId(Guid Value) : StrongId(Value)
{
    public static WorkerId New() => new(Guid.NewGuid());
    public static WorkerId From(Guid value) => new(value);
}

public sealed record VirtualUserId(Guid Value) : StrongId(Value)
{
    public static VirtualUserId New() => new(Guid.NewGuid());
    public static VirtualUserId From(Guid value) => new(value);
}
