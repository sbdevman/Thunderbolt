using FluentAssertions;
using Thunderbolt.Core.Identity;

namespace Thunderbolt.Core.Tests.Identity;

public sealed class StrongIdTests
{
    [Fact]
    public void TestId_New_CreatesUniqueIds()
    {
        var a = TestId.New();
        var b = TestId.New();
        a.Should().NotBe(b);
    }

    [Fact]
    public void TestId_FromGuid_RoundTrips()
    {
        var guid = Guid.NewGuid();
        var id = TestId.From(guid);
        ((Guid)id).Should().Be(guid);
    }

    [Fact]
    public void TestId_FromString_ParsesCorrectly()
    {
        var guid = Guid.NewGuid();
        var id = TestId.From(guid.ToString());
        id.Value.Should().Be(guid);
    }

    [Fact]
    public void TestId_ToString_ContainsGuidValue()
    {
        var guid = Guid.NewGuid();
        var id = TestId.From(guid);
        // Records auto-generate ToString; the base StrongId.ToString returns "N" format
        // but record's PrintMembers overrides it. Verify guid value is present.
        id.ToString().Should().Contain(guid.ToString());
    }

    [Fact]
    public void ImplicitGuidConversion_Works()
    {
        var id = TestId.New();
        Guid guid = id;
        guid.Should().Be(id.Value);
    }

    [Fact]
    public void ScenarioId_New_And_From_Work()
    {
        var id = ScenarioId.New();
        id.Value.Should().NotBeEmpty();
        var fromGuid = ScenarioId.From(id.Value);
        fromGuid.Should().Be(id);
    }

    [Fact]
    public void TenantId_FromString_Works()
    {
        var guid = Guid.NewGuid();
        var id = TenantId.From(guid.ToString());
        id.Value.Should().Be(guid);
    }

    [Fact]
    public void TenantId_New_And_From_Work()
    {
        var id = TenantId.New();
        var fromGuid = TenantId.From(id.Value);
        fromGuid.Should().Be(id);
    }

    [Fact]
    public void WorkerId_New_And_From_Work()
    {
        var id = WorkerId.New();
        var fromGuid = WorkerId.From(id.Value);
        fromGuid.Should().Be(id);
    }

    [Fact]
    public void VirtualUserId_New_And_From_Work()
    {
        var id = VirtualUserId.New();
        var fromGuid = VirtualUserId.From(id.Value);
        fromGuid.Should().Be(id);
    }

    [Fact]
    public void RecordEquality_SameValue_AreEqual()
    {
        var guid = Guid.NewGuid();
        TestId.From(guid).Should().Be(TestId.From(guid));
    }

    [Fact]
    public void RecordEquality_DifferentValue_NotEqual()
    {
        TestId.New().Should().NotBe(TestId.New());
    }
}

