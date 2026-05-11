using Thunderbolt.Core.Scenarios;
using Thunderbolt.Scenarios.Profiles;

namespace Thunderbolt.Scenarios.Builder;

/// <summary>
/// Fluent builder for constructing load test scenarios in C#.
/// 
/// Usage:
///   var scenario = ScenarioBuilder.Create("api-stress")
///       .WithDescription("Stress test the API endpoints")
///       .WithProfile(LoadProfile.RampUp(from: 0, to: 50000, over: TimeSpan.FromMinutes(5)))
///       .WithStep(myStep)
///       .WithAssertion(Assert.ResponseTime.P95.LessThan(TimeSpan.FromSeconds(2)))
///       .Build();
/// </summary>
public sealed class ScenarioBuilder
{
    private string _id = Guid.NewGuid().ToString("N");
    private string _name = string.Empty;
    private string _description = string.Empty;
    private ILoadProfile? _loadProfile;
    private readonly List<IStep> _steps = new();
    private readonly List<IAssertion> _assertions = new();
    private IDataFeeder? _dataFeeder;

    private ScenarioBuilder(string name)
    {
        _name = name;
    }

    public static ScenarioBuilder Create(string name) => new(name);

    public ScenarioBuilder WithId(string id)
    {
        _id = id;
        return this;
    }

    public ScenarioBuilder WithDescription(string description)
    {
        _description = description;
        return this;
    }

    public ScenarioBuilder WithProfile(ILoadProfile profile)
    {
        _loadProfile = profile;
        return this;
    }

    public ScenarioBuilder WithStep(IStep step)
    {
        _steps.Add(step);
        return this;
    }

    public ScenarioBuilder WithThinkTime(TimeSpan duration)
    {
        _steps.Add(new ThinkTimeStep(duration));
        return this;
    }

    public ScenarioBuilder WithAssertion(IAssertion assertion)
    {
        _assertions.Add(assertion);
        return this;
    }

    public ScenarioBuilder WithDataFeeder(IDataFeeder feeder)
    {
        _dataFeeder = feeder;
        return this;
    }

    public IScenario Build()
    {
        if (_loadProfile == null)
        {
            throw new InvalidOperationException("Load profile is required");
        }

        if (_steps.Count == 0)
        {
            throw new InvalidOperationException("At least one step is required");
        }

        return new BuiltScenario
        {
            Id = _id,
            Name = _name,
            Description = _description,
            LoadProfile = _loadProfile,
            Steps = _steps.AsReadOnly(),
            Assertions = _assertions.AsReadOnly(),
            DataFeeder = _dataFeeder
        };
    }

    private sealed class BuiltScenario : IScenario
    {
        public required string Id { get; init; }
        public required string Name { get; init; }
        public required string Description { get; init; }
        public required ILoadProfile LoadProfile { get; init; }
        public required IReadOnlyList<IStep> Steps { get; init; }
        public required IReadOnlyList<IAssertion> Assertions { get; init; }
        public IDataFeeder? DataFeeder { get; init; }
    }
}

/// <summary>
/// A step that pauses execution for a configurable think time.
/// </summary>
internal sealed class ThinkTimeStep : IStep
{
    private readonly TimeSpan _duration;

    public string Name => $"ThinkTime({_duration.TotalMilliseconds}ms)";
    public string Protocol => "none";
    public TimeSpan? ThinkTime => _duration;

    public ThinkTimeStep(TimeSpan duration) => _duration = duration;

    public async Task<StepResult> ExecuteAsync(ScenarioExecutionContext context, CancellationToken ct = default)
    {
        await Task.Delay(_duration, ct);
        return new StepResult
        {
            StepName = Name,
            Success = true,
            DurationMs = _duration.TotalMilliseconds
        };
    }
}

/// <summary>
/// Static factory for creating load profiles.
/// </summary>
public static class LoadProfile
{
    public static ILoadProfile RampUp(int from, int to, TimeSpan over) =>
        new RampUpProfile(from, to, over);

    public static ILoadProfile Constant(int users, TimeSpan duration) =>
        new ConstantProfile(users, duration);

    public static ILoadProfile Steps(params (int Users, TimeSpan Duration)[] stages) =>
        new SteppedProfile(stages);

    public static ILoadProfile Spike(int baseUsers, int peakUsers,
        TimeSpan spikeInterval, TimeSpan spikeDuration, TimeSpan totalDuration) =>
        new SpikeProfile(baseUsers, peakUsers, spikeInterval, spikeDuration, totalDuration);

    public static ILoadProfile Custom(Func<TimeSpan, int> userCountFunc, TimeSpan totalDuration) =>
        new CustomProfile(userCountFunc, totalDuration);
}
