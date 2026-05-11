using Thunderbolt.Core.Models;
using Thunderbolt.Core.Scenarios;

namespace Thunderbolt.Scenarios.Profiles;

public sealed class RampUpProfile : ILoadProfile
{
    public LoadProfileType Type => LoadProfileType.RampUp;
    public TimeSpan TotalDuration { get; }
    public int FromUsers { get; }
    public int ToUsers { get; }

    public RampUpProfile(int fromUsers, int toUsers, TimeSpan duration)
    {
        FromUsers = fromUsers;
        ToUsers = toUsers;
        TotalDuration = duration;
    }

    public int GetTargetUserCount(TimeSpan elapsed)
    {
        if (elapsed >= TotalDuration)
        {
            return ToUsers;
        }

        var progress = elapsed.TotalMilliseconds / TotalDuration.TotalMilliseconds;
        return FromUsers + (int)((ToUsers - FromUsers) * progress);
    }
}

public sealed class ConstantProfile : ILoadProfile
{
    public LoadProfileType Type => LoadProfileType.Constant;
    public TimeSpan TotalDuration { get; }
    public int Users { get; }

    public ConstantProfile(int users, TimeSpan duration)
    {
        Users = users;
        TotalDuration = duration;
    }

    public int GetTargetUserCount(TimeSpan elapsed) => Users;
}

public sealed class SteppedProfile : ILoadProfile
{
    public LoadProfileType Type => LoadProfileType.Steps;
    public TimeSpan TotalDuration { get; }
    public IReadOnlyList<(int Users, TimeSpan Duration)> Stages { get; }

    public SteppedProfile(IReadOnlyList<(int Users, TimeSpan Duration)> stages)
    {
        Stages = stages;
        TotalDuration = TimeSpan.FromTicks(stages.Sum(s => s.Duration.Ticks));
    }

    public int GetTargetUserCount(TimeSpan elapsed)
    {
        var accumulated = TimeSpan.Zero;
        foreach (var (users, duration) in Stages)
        {
            accumulated += duration;
            if (elapsed <= accumulated)
            {
                return users;
            }
        }
        return Stages[^1].Users;
    }
}

public sealed class SpikeProfile : ILoadProfile
{
    public LoadProfileType Type => LoadProfileType.Spike;
    public TimeSpan TotalDuration { get; }
    public int BaseUsers { get; }
    public int PeakUsers { get; }
    public TimeSpan SpikeInterval { get; }
    public TimeSpan SpikeDuration { get; }

    public SpikeProfile(int baseUsers, int peakUsers, TimeSpan spikeInterval,
        TimeSpan spikeDuration, TimeSpan totalDuration)
    {
        BaseUsers = baseUsers;
        PeakUsers = peakUsers;
        SpikeInterval = spikeInterval;
        SpikeDuration = spikeDuration;
        TotalDuration = totalDuration;
    }

    public int GetTargetUserCount(TimeSpan elapsed)
    {
        if (SpikeInterval == TimeSpan.Zero)
        {
            return BaseUsers;
        }

        var cyclePosition = elapsed.TotalMilliseconds % SpikeInterval.TotalMilliseconds;
        return cyclePosition <= SpikeDuration.TotalMilliseconds ? PeakUsers : BaseUsers;
    }
}

public sealed class CustomProfile : ILoadProfile
{
    public LoadProfileType Type => LoadProfileType.Custom;
    public TimeSpan TotalDuration { get; }
    private readonly Func<TimeSpan, int> _userCountFunc;

    public CustomProfile(Func<TimeSpan, int> userCountFunc, TimeSpan totalDuration)
    {
        _userCountFunc = userCountFunc;
        TotalDuration = totalDuration;
    }

    public int GetTargetUserCount(TimeSpan elapsed) => _userCountFunc(elapsed);
}
