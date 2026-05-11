using FluentAssertions;
using Thunderbolt.Core.Models;
using Thunderbolt.Core.Protocols;
using Thunderbolt.Protocols.Http;

namespace Thunderbolt.Protocols.Tests;

public sealed class HttpProtocolHandlerTests
{
    [Fact]
    public void ProtocolName_IsHttp()
    {
        var handler = new HttpProtocolHandler();
        handler.ProtocolName.Should().Be("http");
    }

    [Fact]
    public async Task InitializeAsync_ConfiguresClient()
    {
        var handler = new HttpProtocolHandler();
        await handler.InitializeAsync(new ProtocolConfiguration
        {
            ProtocolType = ProtocolType.Http,
            BaseUrl = "https://httpbin.org",
            MaxConcurrentConnections = 50,
            ValidateCertificates = false,
            DefaultHeaders = new Dictionary<string, string> { ["X-Test"] = "1" }
        });
        // No throw = success
        await handler.DisposeAsync();
    }

    [Fact]
    public async Task ExecuteAsync_InvalidHost_ReturnsError()
    {
        var handler = new HttpProtocolHandler();
        await handler.InitializeAsync(new ProtocolConfiguration
        {
            ProtocolType = ProtocolType.Http,
            ValidateCertificates = false
        });

        var result = await handler.ExecuteAsync(new RequestContext
        {
            Endpoint = "http://invalid-host-that-does-not-exist-12345.local/test",
            Method = "GET",
            Timeout = TimeSpan.FromSeconds(2)
        });

        result.IsError.Should().BeTrue();
        result.StatusCode.Should().Be(0);
        result.ErrorMessage.Should().Contain("HTTP error");
        await handler.DisposeAsync();
    }
}

public sealed class HttpProtocolPluginTests
{
    [Fact]
    public void Properties_AreCorrect()
    {
        var plugin = new HttpProtocolPlugin();
        plugin.ProtocolName.Should().Be("http");
        plugin.ProtocolType.Should().Be(ProtocolType.Http);
        plugin.Version.Should().Be("1.0.0");
        plugin.Description.Should().Contain("HTTP");
    }

    [Fact]
    public void CreateHandler_ReturnsHttpProtocolHandler()
    {
        var plugin = new HttpProtocolPlugin();
        plugin.CreateHandler().Should().BeOfType<HttpProtocolHandler>();
    }

    [Fact]
    public void GetStepTypes_ReturnsEmpty()
    {
        var plugin = new HttpProtocolPlugin();
        plugin.GetStepTypes().Should().BeEmpty();
    }

    [Fact]
    public async Task InitializeAndShutdown_NoOp()
    {
        var plugin = new HttpProtocolPlugin();
        await plugin.InitializeAsync();
        await plugin.ShutdownAsync();
    }
}

public sealed class ProtocolConfigurationTests
{
    [Fact]
    public void Defaults_AreCorrect()
    {
        var config = new ProtocolConfiguration { ProtocolType = ProtocolType.Http };
        config.MaxConcurrentConnections.Should().Be(100);
        config.DefaultTimeout.Should().Be(TimeSpan.FromSeconds(30));
        config.ValidateCertificates.Should().BeTrue();
        config.DefaultHeaders.Should().BeEmpty();
        config.ExtendedProperties.Should().BeEmpty();
    }
}

public sealed class RequestContextTests
{
    [Fact]
    public void Defaults_AreCorrect()
    {
        var ctx = new RequestContext { Endpoint = "/api", Method = "GET" };
        ctx.Timeout.Should().Be(TimeSpan.FromSeconds(30));
        ctx.Headers.Should().BeEmpty();
        ctx.Body.Should().BeNull();
        ctx.Properties.Should().BeEmpty();
    }
}

public sealed class ResponseResultTests
{
    [Fact]
    public void Defaults_AreCorrect()
    {
        var result = new ResponseResult { StatusCode = 200, DurationMs = 50 };
        result.TtfbMs.Should().Be(0);
        result.IsError.Should().BeFalse();
        result.ResponseHeaders.Should().BeEmpty();
        result.ResponseBody.Should().BeNull();
    }
}

