using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using NSubstitute;
using Thunderbolt.Api.Contracts;
using Thunderbolt.Api.Middleware;

namespace Thunderbolt.Api.Tests.Middleware;

public sealed class ExceptionHandlingMiddlewareTests
{
    private async Task<(int statusCode, ApiError? body)> InvokeWithException(Exception ex)
    {
        var ctx = new DefaultHttpContext();
        ctx.Response.Body = new MemoryStream();

        var mw = new ExceptionHandlingMiddleware(
            _ => throw ex,
            Substitute.For<ILogger<ExceptionHandlingMiddleware>>());

        await mw.InvokeAsync(ctx);

        ctx.Response.Body.Seek(0, SeekOrigin.Begin);
        var body = await JsonSerializer.DeserializeAsync<ApiError>(ctx.Response.Body,
            new JsonSerializerOptions { PropertyNameCaseInsensitive = true });

        return (ctx.Response.StatusCode, body);
    }

    [Fact]
    public async Task ArgumentException_Returns400()
    {
        var (status, body) = await InvokeWithException(new ArgumentException("bad arg"));
        status.Should().Be(400);
        body!.Code.Should().Be("VALIDATION_ERROR");
    }

    [Fact]
    public async Task UnauthorizedAccessException_Returns403()
    {
        var (status, body) = await InvokeWithException(new UnauthorizedAccessException("no access"));
        status.Should().Be(403);
        body!.Code.Should().Be("FORBIDDEN");
    }

    [Fact]
    public async Task KeyNotFoundException_Returns404()
    {
        var (status, body) = await InvokeWithException(new KeyNotFoundException("not found"));
        status.Should().Be(404);
        body!.Code.Should().Be("NOT_FOUND");
    }

    [Fact]
    public async Task TimeoutException_Returns504()
    {
        var (status, body) = await InvokeWithException(new TimeoutException("timeout"));
        status.Should().Be(504);
        body!.Code.Should().Be("TIMEOUT");
    }

    [Fact]
    public async Task GenericException_Returns500()
    {
        var (status, body) = await InvokeWithException(new Exception("boom"));
        status.Should().Be(500);
        body!.Code.Should().Be("INTERNAL_ERROR");
    }

    [Fact]
    public async Task OperationCancelled_WhenClientDisconnected_DoesNotWriteBody()
    {
        var ctx = new DefaultHttpContext();
        var cts = new CancellationTokenSource();
        cts.Cancel();
        ctx.RequestAborted = cts.Token;
        ctx.Response.Body = new MemoryStream();

        var mw = new ExceptionHandlingMiddleware(
            _ => throw new OperationCanceledException(cts.Token),
            Substitute.For<ILogger<ExceptionHandlingMiddleware>>());

        await mw.InvokeAsync(ctx);

        ctx.Response.Body.Length.Should().Be(0);
    }

    [Fact]
    public async Task NoException_PassesThrough()
    {
        var called = false;
        var ctx = new DefaultHttpContext();
        var mw = new ExceptionHandlingMiddleware(
            _ => { called = true; return Task.CompletedTask; },
            Substitute.For<ILogger<ExceptionHandlingMiddleware>>());

        await mw.InvokeAsync(ctx);

        called.Should().BeTrue();
    }
}

