using FluentAssertions;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Thunderbolt.Core.Models;
using Thunderbolt.Core.Protocols;
using Thunderbolt.Plugins.Registry;

namespace Thunderbolt.Protocols.Tests;

public sealed class ProtocolRegistryTests
{
    private readonly ProtocolRegistry _registry = new(Substitute.For<ILogger<ProtocolRegistry>>());

    private static IProtocolPlugin MakePlugin(string name = "http")
    {
        var plugin = Substitute.For<IProtocolPlugin>();
        plugin.ProtocolName.Returns(name);
        plugin.ProtocolType.Returns(ProtocolType.Http);
        plugin.CreateHandler().Returns(Substitute.For<IProtocolHandler>());
        return plugin;
    }

    [Fact]
    public void Register_And_Get_Works()
    {
        var plugin = MakePlugin();
        _registry.Register(plugin);
        _registry.Get("http").Should().NotBeNull();
    }

    [Fact]
    public void Get_CaseInsensitive()
    {
        _registry.Register(MakePlugin("HTTP"));
        _registry.Get("http").Should().NotBeNull();
    }

    [Fact]
    public void Get_NotRegistered_ReturnsNull()
    {
        _registry.Get("grpc").Should().BeNull();
    }

    [Fact]
    public void HasProtocol_Works()
    {
        _registry.Register(MakePlugin());
        _registry.HasProtocol("http").Should().BeTrue();
        _registry.HasProtocol("grpc").Should().BeFalse();
    }

    [Fact]
    public void CreateHandler_Works()
    {
        _registry.Register(MakePlugin());
        _registry.CreateHandler("http").Should().NotBeNull();
    }

    [Fact]
    public void CreateHandler_NotRegistered_ReturnsNull()
    {
        _registry.CreateHandler("grpc").Should().BeNull();
    }

    [Fact]
    public void GetAll_ReturnsRegistered()
    {
        _registry.Register(MakePlugin("http"));
        _registry.Register(MakePlugin("grpc"));
        _registry.GetAll().Should().HaveCount(2);
    }

    [Fact]
    public void Register_SameProtocol_OverwritesPrevious()
    {
        _registry.Register(MakePlugin("http"));
        _registry.Register(MakePlugin("http"));
        _registry.GetAll().Should().HaveCount(1);
    }
}

