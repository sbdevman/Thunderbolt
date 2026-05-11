using FluentAssertions;
using NSubstitute;
using Thunderbolt.Core.Scenarios;
using Thunderbolt.Scenarios.Builder;
using Thunderbolt.Scenarios.Profiles;

namespace Thunderbolt.Scenarios.Tests.Builder;

public sealed class ScenarioBuilderTests
{
    private static IStep MakeStep()
    {
        var step = Substitute.For<IStep>();
        step.Name.Returns("step1");
        step.Protocol.Returns("http");
        return step;
    }

    [Fact]
    public void Build_WithProfileAndStep_Succeeds()
    {
        var scenario = ScenarioBuilder.Create("test")
            .WithDescription("desc")
            .WithProfile(new ConstantProfile(10, TimeSpan.FromSeconds(30)))
            .WithStep(MakeStep())
            .Build();

        scenario.Name.Should().Be("test");
        scenario.Description.Should().Be("desc");
        scenario.Steps.Should().HaveCount(1);
        scenario.LoadProfile.Should().BeOfType<ConstantProfile>();
    }

    [Fact]
    public void Build_WithoutProfile_Throws()
    {
        var act = () => ScenarioBuilder.Create("test")
            .WithStep(MakeStep())
            .Build();
        act.Should().Throw<InvalidOperationException>().WithMessage("*profile*");
    }

    [Fact]
    public void Build_WithoutSteps_Throws()
    {
        var act = () => ScenarioBuilder.Create("test")
            .WithProfile(new ConstantProfile(10, TimeSpan.FromSeconds(30)))
            .Build();
        act.Should().Throw<InvalidOperationException>().WithMessage("*step*");
    }

    [Fact]
    public void WithId_SetsCustomId()
    {
        var scenario = ScenarioBuilder.Create("test")
            .WithId("custom-id")
            .WithProfile(new ConstantProfile(10, TimeSpan.FromSeconds(30)))
            .WithStep(MakeStep())
            .Build();
        scenario.Id.Should().Be("custom-id");
    }

    [Fact]
    public void WithThinkTime_AddsThinkTimeStep()
    {
        var scenario = ScenarioBuilder.Create("test")
            .WithProfile(new ConstantProfile(10, TimeSpan.FromSeconds(30)))
            .WithStep(MakeStep())
            .WithThinkTime(TimeSpan.FromMilliseconds(500))
            .Build();
        scenario.Steps.Should().HaveCount(2);
        scenario.Steps[1].Name.Should().Contain("ThinkTime");
    }

    [Fact]
    public void WithAssertion_AddsAssertion()
    {
        var assertion = Substitute.For<IAssertion>();
        var scenario = ScenarioBuilder.Create("test")
            .WithProfile(new ConstantProfile(10, TimeSpan.FromSeconds(30)))
            .WithStep(MakeStep())
            .WithAssertion(assertion)
            .Build();
        scenario.Assertions.Should().HaveCount(1);
    }

    [Fact]
    public void WithDataFeeder_SetsFeeder()
    {
        var feeder = Substitute.For<IDataFeeder>();
        var scenario = ScenarioBuilder.Create("test")
            .WithProfile(new ConstantProfile(10, TimeSpan.FromSeconds(30)))
            .WithStep(MakeStep())
            .WithDataFeeder(feeder)
            .Build();
        scenario.DataFeeder.Should().NotBeNull();
    }
}

public sealed class ThinkTimeStepTests
{
    [Fact]
    public async Task ExecuteAsync_WaitsAndReturnsSuccess()
    {
        var scenario = ScenarioBuilder.Create("test")
            .WithProfile(new ConstantProfile(1, TimeSpan.FromSeconds(1)))
            .WithThinkTime(TimeSpan.FromMilliseconds(10))
            .WithStep(Substitute.For<IStep>())
            .Build();

        var thinkStep = scenario.Steps.First(s => s.Name.Contains("ThinkTime"));
        var ctx = new ScenarioExecutionContext
        {
            TestId = "t", ScenarioId = "s", VirtualUserId = "v",
            TenantId = "t", Services = Substitute.For<IServiceProvider>()
        };

        var result = await thinkStep.ExecuteAsync(ctx);
        result.Success.Should().BeTrue();
        result.DurationMs.Should().Be(10);
    }
}

public sealed class LoadProfileFactoryTests
{
    [Fact]
    public void RampUp_CreatesRampUpProfile() =>
        LoadProfile.RampUp(0, 100, TimeSpan.FromMinutes(1)).Should().BeOfType<RampUpProfile>();

    [Fact]
    public void Constant_CreatesConstantProfile() =>
        LoadProfile.Constant(50, TimeSpan.FromMinutes(1)).Should().BeOfType<ConstantProfile>();

    [Fact]
    public void Steps_CreatesSteppedProfile() =>
        LoadProfile.Steps((10, TimeSpan.FromSeconds(30)), (50, TimeSpan.FromSeconds(30)))
            .Should().BeOfType<SteppedProfile>();

    [Fact]
    public void Spike_CreatesSpikeProfile() =>
        LoadProfile.Spike(10, 100, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(5),
            TimeSpan.FromMinutes(5)).Should().BeOfType<SpikeProfile>();

    [Fact]
    public void Custom_CreatesCustomProfile() =>
        LoadProfile.Custom(_ => 42, TimeSpan.FromMinutes(1)).Should().BeOfType<CustomProfile>();
}

