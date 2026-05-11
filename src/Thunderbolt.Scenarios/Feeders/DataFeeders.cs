using Thunderbolt.Core.Scenarios;

namespace Thunderbolt.Scenarios.Feeders;

/// <summary>
/// CSV data feeder with round-robin, random, or unique access modes.
/// </summary>
public sealed class CsvDataFeeder : IDataFeeder
{
    private readonly List<Dictionary<string, object>> _records = new();
    private readonly FeedStrategy _strategy;
    private int _index;
    private readonly Random _random = new();

    public string Name { get; }

    public enum FeedStrategy { RoundRobin, Random, Unique }

    public CsvDataFeeder(string name, string csvContent, FeedStrategy strategy = FeedStrategy.RoundRobin)
    {
        Name = name;
        _strategy = strategy;
        ParseCsv(csvContent);
    }

    public static CsvDataFeeder FromFile(string name, string filePath,
        FeedStrategy strategy = FeedStrategy.RoundRobin)
    {
        var content = File.ReadAllText(filePath);
        return new CsvDataFeeder(name, content, strategy);
    }

    public Dictionary<string, object> GetNext()
    {
        if (_records.Count == 0)
        {
            return new Dictionary<string, object>();
        }

        var record = _strategy switch
        {
            FeedStrategy.RoundRobin => _records[_index++ % _records.Count],
            FeedStrategy.Random => _records[_random.Next(_records.Count)],
            FeedStrategy.Unique => _index < _records.Count
                ? _records[_index++]
                : throw new InvalidOperationException("Data feeder exhausted"),
            _ => _records[0]
        };

        return new Dictionary<string, object>(record);
    }

    public void Reset()
    {
        _index = 0;
    }

    private void ParseCsv(string content)
    {
        var lines = content.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (lines.Length < 2)
        {
            return;
        }

        var headers = lines[0].Split(',').Select(h => h.Trim()).ToArray();
        for (var i = 1; i < lines.Length; i++)
        {
            var values = lines[i].Split(',').Select(v => v.Trim()).ToArray();
            var record = new Dictionary<string, object>();
            for (var j = 0; j < Math.Min(headers.Length, values.Length); j++)
            {
                record[headers[j]] = values[j];
            }
            _records.Add(record);
        }
    }
}

/// <summary>
/// JSON array data feeder.
/// </summary>
public sealed class JsonDataFeeder : IDataFeeder
{
    private readonly List<Dictionary<string, object>> _records;
    private int _index;

    public string Name { get; }

    public JsonDataFeeder(string name, List<Dictionary<string, object>> records)
    {
        Name = name;
        _records = records;
    }

    public Dictionary<string, object> GetNext()
    {
        if (_records.Count == 0)
        {
            return new Dictionary<string, object>();
        }

        return new Dictionary<string, object>(_records[_index++ % _records.Count]);
    }

    public void Reset()
    {
        _index = 0;
    }
}
