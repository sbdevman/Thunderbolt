using FluentAssertions;
using Thunderbolt.Core.Aggregates;
using Thunderbolt.Core.Events;

namespace Thunderbolt.Core.Tests.Aggregates;

public sealed class TenantAggregateTests
{
    private readonly TenantAggregate _sut = new();
    private readonly DateTimeOffset _now = DateTimeOffset.UtcNow;

    [Fact]
    public void Apply_TenantCreated_SetsAllProperties()
    {
        _sut.Apply(new TenantCreated("t1", "Acme", "admin@acme.com", _now));

        _sut.Id.Should().Be("t1");
        _sut.Name.Should().Be("Acme");
        _sut.AdminEmail.Should().Be("admin@acme.com");
        _sut.CreatedAt.Should().Be(_now);
        _sut.IsSuspended.Should().BeFalse();
        _sut.Version.Should().Be(1);
    }

    [Fact]
    public void Apply_TenantUpdated_ChangesName()
    {
        _sut.Apply(new TenantCreated("t1", "Old", "a@b.com", _now));
        _sut.Apply(new TenantUpdated("t1", "New", _now));

        _sut.Name.Should().Be("New");
        _sut.Version.Should().Be(2);
    }

    [Fact]
    public void Apply_TenantSuspended_SetsSuspensionFields()
    {
        _sut.Apply(new TenantCreated("t1", "Acme", "a@b.com", _now));
        _sut.Apply(new TenantSuspended("t1", "Non-payment", _now));

        _sut.IsSuspended.Should().BeTrue();
        _sut.SuspensionReason.Should().Be("Non-payment");
        _sut.Version.Should().Be(2);
    }
}

