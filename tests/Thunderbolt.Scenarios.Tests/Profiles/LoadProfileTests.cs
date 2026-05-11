using FluentAssertions;
using Thunderbolt.Core.Models;
using Thunderbolt.Scenarios.Profiles;

namespace Thunderbolt.Scenarios.Tests.Profiles;

public sealed class RampUpProfileTests
{
    [Fact]
    public void Type_IsRampUp() =>
        new RampUpProfile(0, 100, TimeSpan.FromSeconds(60)).Type.Should().Be(LoadProfileType.RampUp);

    [Fact]
    public void GetTargetUserCount_AtZero_ReturnsFromUsers() =>
        new RampUpProfile(10, 100, TimeSpan.FromSeconds(60))
            .GetTargetUserCount(TimeSpan.Zero).Should().Be(10);

    [Fact]
    public void GetTargetUserCount_AtHalf_ReturnsMidpoint() =>
        new RampUpProfile(0, 100, TimeSpan.FromSeconds(60))
            .GetTargetUserCount(TimeSpan.FromSeconds(30)).Should().Be(50);

    [Fact]
    public void GetTargetUserCount_AtEnd_ReturnsToUsers() =>
        new RampUpProfile(0, 100, TimeSpan.FromSeconds(60))
            .GetTargetUserCount(TimeSpan.FromSeconds(60)).Should().Be(100);

    [Fact]
    public void GetTargetUserCount_PastEnd_ReturnsToUsers() =>
        new RampUpProfile(0, 100, TimeSpan.FromSeconds(60))
            .GetTargetUserCount(TimeSpan.FromSeconds(120)).Should().Be(100);
}

public sealed class ConstantProfileTests
{
    [Fact]
    public void Type_IsConstant() =>
        new ConstantProfile(50, TimeSpan.FromSeconds(30)).Type.Should().Be(LoadProfileType.Constant);

    [Fact]
    public void GetTargetUserCount_AlwaysReturnsUsers()
    {
        var profile = new ConstantProfile(50, TimeSpan.FromSeconds(30));
        profile.GetTargetUserCount(TimeSpan.Zero).Should().Be(50);
        profile.GetTargetUserCount(TimeSpan.FromSeconds(15)).Should().Be(50);
        profile.GetTargetUserCount(TimeSpan.FromSeconds(100)).Should().Be(50);
    }

    [Fact]
    public void TotalDuration_IsCorrect() =>
        new ConstantProfile(10, TimeSpan.FromMinutes(5)).TotalDuration.Should().Be(TimeSpan.FromMinutes(5));
}

public sealed class SteppedProfileTests
{
    private readonly SteppedProfile _profile = new(new List<(int, TimeSpan)>
    {
        (10, TimeSpan.FromSeconds(30)),
        (50, TimeSpan.FromSeconds(30)),
        (100, TimeSpan.FromSeconds(30))
    });

    [Fact]
    public void Type_IsSteps() => _profile.Type.Should().Be(LoadProfileType.Steps);

    [Fact]
    public void TotalDuration_IsSumOfStages() =>
        _profile.TotalDuration.Should().Be(TimeSpan.FromSeconds(90));

    [Fact]
    public void GetTargetUserCount_InFirstStage() =>
        _profile.GetTargetUserCount(TimeSpan.FromSeconds(15)).Should().Be(10);

    [Fact]
    public void GetTargetUserCount_InSecondStage() =>
        _profile.GetTargetUserCount(TimeSpan.FromSeconds(45)).Should().Be(50);

    [Fact]
    public void GetTargetUserCount_InLastStage() =>
        _profile.GetTargetUserCount(TimeSpan.FromSeconds(75)).Should().Be(100);

    [Fact]
    public void GetTargetUserCount_PastEnd_ReturnsLast() =>
        _profile.GetTargetUserCount(TimeSpan.FromSeconds(200)).Should().Be(100);
}

public sealed class SpikeProfileTests
{
    [Fact]
    public void Type_IsSpike() =>
        new SpikeProfile(10, 100, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(5),
            TimeSpan.FromMinutes(5)).Type.Should().Be(LoadProfileType.Spike);

    [Fact]
    public void GetTargetUserCount_DuringSpike_ReturnsPeakUsers()
    {
        var profile = new SpikeProfile(10, 100, TimeSpan.FromSeconds(30),
            TimeSpan.FromSeconds(5), TimeSpan.FromMinutes(5));
        profile.GetTargetUserCount(TimeSpan.FromSeconds(2)).Should().Be(100);
    }

    [Fact]
    public void GetTargetUserCount_OutsideSpike_ReturnsBaseUsers()
    {
        var profile = new SpikeProfile(10, 100, TimeSpan.FromSeconds(30),
            TimeSpan.FromSeconds(5), TimeSpan.FromMinutes(5));
        profile.GetTargetUserCount(TimeSpan.FromSeconds(10)).Should().Be(10);
    }

    [Fact]
    public void GetTargetUserCount_ZeroInterval_ReturnsBaseUsers()
    {
        var profile = new SpikeProfile(10, 100, TimeSpan.Zero,
            TimeSpan.FromSeconds(5), TimeSpan.FromMinutes(5));
        profile.GetTargetUserCount(TimeSpan.FromSeconds(2)).Should().Be(10);
    }
}

public sealed class CustomProfileTests
{
    [Fact]
    public void Type_IsCustom() =>
        new CustomProfile(_ => 42, TimeSpan.FromMinutes(1)).Type.Should().Be(LoadProfileType.Custom);

    [Fact]
    public void GetTargetUserCount_DelegatesToFunc()
    {
        var profile = new CustomProfile(elapsed => (int)elapsed.TotalSeconds * 2,
            TimeSpan.FromMinutes(1));
        profile.GetTargetUserCount(TimeSpan.FromSeconds(10)).Should().Be(20);
    }
}

