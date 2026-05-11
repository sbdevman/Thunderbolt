using FluentAssertions;
using Thunderbolt.Core.Tenancy;

namespace Thunderbolt.Core.Tests.Tenancy;

public sealed class TenantContextTests
{
    [Fact]
    public void IsResolved_WhenTenantIdEmpty_ReturnsFalse()
    {
        var ctx = new TenantContext();
        ctx.IsResolved.Should().BeFalse();
    }

    [Fact]
    public void IsResolved_WhenTenantIdSet_ReturnsTrue()
    {
        var ctx = new TenantContext { TenantId = "t1" };
        ctx.IsResolved.Should().BeTrue();
    }

    [Fact]
    public void IsResolved_WhenTenantIdNull_ReturnsFalse()
    {
        var ctx = new TenantContext { TenantId = null! };
        ctx.IsResolved.Should().BeFalse();
    }

    [Fact]
    public void Properties_AreReadWrite()
    {
        var ctx = new TenantContext
        {
            TenantId = "t1",
            TenantName = "Acme"
        };
        ctx.TenantId.Should().Be("t1");
        ctx.TenantName.Should().Be("Acme");
    }
}

