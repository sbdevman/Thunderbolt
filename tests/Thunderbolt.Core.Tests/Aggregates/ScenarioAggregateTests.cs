using FluentAssertions;
using Thunderbolt.Core.Aggregates;
using Thunderbolt.Core.Events;

namespace Thunderbolt.Core.Tests.Aggregates;

public sealed class ScenarioAggregateTests
{
    private readonly ScenarioAggregate _sut = new();
    private readonly DateTimeOffset _now = DateTimeOffset.UtcNow;

    [Fact]
    public void Apply_ScenarioRegistered_SetsAllProperties()
    {
        _sut.Apply(new ScenarioRegistered("s1", "t1", "Load Test", "http", "{}", _now));

        _sut.Id.Should().Be("s1");
        _sut.TenantId.Should().Be("t1");
        _sut.Name.Should().Be("Load Test");
        _sut.Protocol.Should().Be("http");
        _sut.DefinitionJson.Should().Be("{}");
        _sut.CreatedAt.Should().Be(_now);
        _sut.Version.Should().Be(1);
        _sut.IsDeleted.Should().BeFalse();
    }

    [Fact]
    public void Apply_ScenarioUpdated_OverwritesNameAndDefinition()
    {
        _sut.Apply(new ScenarioRegistered("s1", "t1", "Old", "http", "{}", _now));
        _sut.Apply(new ScenarioUpdated("s1", "t1", "New", "{\"v\":2}", _now.AddMinutes(1)));

        _sut.Name.Should().Be("New");
        _sut.DefinitionJson.Should().Be("{\"v\":2}");
        _sut.UpdatedAt.Should().Be(_now.AddMinutes(1));
        _sut.Version.Should().Be(2);
    }

    [Fact]
    public void Apply_ScenarioDeleted_SetsIsDeleted()
    {
        _sut.Apply(new ScenarioRegistered("s1", "t1", "Test", "http", "{}", _now));
        _sut.Apply(new ScenarioDeleted("s1", "t1", _now));

        _sut.IsDeleted.Should().BeTrue();
        _sut.Version.Should().Be(2);
    }
}

