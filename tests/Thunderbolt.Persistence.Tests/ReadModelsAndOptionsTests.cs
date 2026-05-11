using FluentAssertions;
using Thunderbolt.Core.Models;
using Thunderbolt.Persistence.Projections;
using Thunderbolt.Persistence.Configuration;

namespace Thunderbolt.Persistence.Tests;

public sealed class ReadModelsTests
{
    [Fact]
    public void LoadTestSummary_DefaultValues()
    {
        var summary = new LoadTestSummary();
        summary.Id.Should().BeEmpty();
        summary.Status.Should().Be(TestStatus.Created);
        summary.WorkerCount.Should().Be(0);
        summary.TotalRequests.Should().Be(0);
        summary.AvgMs.Should().Be(0);
        summary.BytesSent.Should().Be(0);
        summary.FailureReason.Should().BeNull();
        summary.AssertionsPassed.Should().BeNull();
        summary.DurationSeconds.Should().BeNull();
    }

    [Fact]
    public void ScenarioReadModel_DefaultValues()
    {
        var model = new ScenarioReadModel();
        model.Id.Should().BeEmpty();
        model.IsDeleted.Should().BeFalse();
        model.UpdatedAt.Should().BeNull();
    }

    [Fact]
    public void TenantReadModel_DefaultValues()
    {
        var model = new TenantReadModel();
        model.Id.Should().BeEmpty();
        model.IsSuspended.Should().BeFalse();
    }
}

public sealed class MartenOptionsTests
{
    [Fact]
    public void DefaultValues()
    {
        var opts = new MartenOptions();
        opts.ConnectionString.Should().BeEmpty();
        opts.SchemaName.Should().Be("thunderbolt");
        opts.UseConjoindTenancy.Should().BeTrue();
        opts.AutoCreateSchemaObjects.Should().BeTrue();
        MartenOptions.SectionName.Should().Be("Marten");
    }
}

