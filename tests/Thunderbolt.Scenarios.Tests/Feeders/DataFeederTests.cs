using FluentAssertions;
using Thunderbolt.Scenarios.Feeders;

namespace Thunderbolt.Scenarios.Tests.Feeders;

public sealed class CsvDataFeederTests
{
    private const string Csv = "name,age\nAlice,30\nBob,25\nCharlie,35";

    [Fact]
    public void RoundRobin_CyclesThroughRecords()
    {
        var feeder = new CsvDataFeeder("test", Csv, CsvDataFeeder.FeedStrategy.RoundRobin);
        feeder.GetNext()["name"].Should().Be("Alice");
        feeder.GetNext()["name"].Should().Be("Bob");
        feeder.GetNext()["name"].Should().Be("Charlie");
        feeder.GetNext()["name"].Should().Be("Alice"); // wraps
    }

    [Fact]
    public void Random_ReturnsRecords()
    {
        var feeder = new CsvDataFeeder("test", Csv, CsvDataFeeder.FeedStrategy.Random);
        var row = feeder.GetNext();
        row.Should().ContainKey("name");
        row.Should().ContainKey("age");
    }

    [Fact]
    public void Unique_ThrowsWhenExhausted()
    {
        var feeder = new CsvDataFeeder("test", Csv, CsvDataFeeder.FeedStrategy.Unique);
        feeder.GetNext(); feeder.GetNext(); feeder.GetNext();
        var act = () => feeder.GetNext();
        act.Should().Throw<InvalidOperationException>().WithMessage("*exhausted*");
    }

    [Fact]
    public void Reset_RestartsIndex()
    {
        var feeder = new CsvDataFeeder("test", Csv, CsvDataFeeder.FeedStrategy.RoundRobin);
        feeder.GetNext(); feeder.GetNext();
        feeder.Reset();
        feeder.GetNext()["name"].Should().Be("Alice");
    }

    [Fact]
    public void EmptyCsv_ReturnsEmptyDictionary()
    {
        var feeder = new CsvDataFeeder("test", "");
        feeder.GetNext().Should().BeEmpty();
    }

    [Fact]
    public void HeaderOnly_ReturnsEmptyDictionary()
    {
        var feeder = new CsvDataFeeder("test", "col1,col2");
        feeder.GetNext().Should().BeEmpty();
    }

    [Fact]
    public void GetNext_ReturnsNewDictionaryInstance()
    {
        var feeder = new CsvDataFeeder("test", Csv);
        var a = feeder.GetNext();
        feeder.Reset();
        var b = feeder.GetNext();
        a.Should().NotBeSameAs(b);
    }

    [Fact]
    public void Name_IsSet() =>
        new CsvDataFeeder("myFeeder", Csv).Name.Should().Be("myFeeder");
}

public sealed class JsonDataFeederTests
{
    [Fact]
    public void CyclesThroughRecords()
    {
        var data = new List<Dictionary<string, object>>
        {
            new() { ["x"] = "1" },
            new() { ["x"] = "2" }
        };
        var feeder = new JsonDataFeeder("test", data);
        feeder.GetNext()["x"].Should().Be("1");
        feeder.GetNext()["x"].Should().Be("2");
        feeder.GetNext()["x"].Should().Be("1"); // wraps
    }

    [Fact]
    public void EmptyData_ReturnsEmptyDictionary()
    {
        var feeder = new JsonDataFeeder("test", new List<Dictionary<string, object>>());
        feeder.GetNext().Should().BeEmpty();
    }

    [Fact]
    public void Reset_RestartsIndex()
    {
        var data = new List<Dictionary<string, object>>
        {
            new() { ["a"] = "1" },
            new() { ["a"] = "2" }
        };
        var feeder = new JsonDataFeeder("test", data);
        feeder.GetNext(); feeder.GetNext();
        feeder.Reset();
        feeder.GetNext()["a"].Should().Be("1");
    }
}

