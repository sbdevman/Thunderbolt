using System.Net;
using System.Text.Json;
using Thunderbolt.Api.Contracts;

namespace Thunderbolt.Api.Middleware;

/// <summary>
/// Global exception handler that returns consistent JSON error responses.
/// </summary>
public sealed class ExceptionHandlingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<ExceptionHandlingMiddleware> _logger;

    public ExceptionHandlingMiddleware(RequestDelegate next, ILogger<ExceptionHandlingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        try
        {
            await _next(context);
        }
        catch (ArgumentException ex)
        {
            await WriteErrorAsync(context, HttpStatusCode.BadRequest,
                "VALIDATION_ERROR", ex.Message);
        }
        catch (UnauthorizedAccessException ex)
        {
            await WriteErrorAsync(context, HttpStatusCode.Forbidden,
                "FORBIDDEN", ex.Message);
        }
        catch (KeyNotFoundException ex)
        {
            await WriteErrorAsync(context, HttpStatusCode.NotFound,
                "NOT_FOUND", ex.Message);
        }
        catch (TimeoutException ex)
        {
            _logger.LogWarning(ex, "Request timed out");
            await WriteErrorAsync(context, HttpStatusCode.GatewayTimeout,
                "TIMEOUT", "The request timed out");
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            // Client disconnected, nothing to do
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Unhandled exception processing request {Method} {Path}",
                context.Request.Method, context.Request.Path);
            await WriteErrorAsync(context, HttpStatusCode.InternalServerError,
                "INTERNAL_ERROR", "An unexpected error occurred");
        }
    }

    private static async Task WriteErrorAsync(
        HttpContext context,
        HttpStatusCode statusCode,
        string code,
        string message)
    {
        if (context.Response.HasStarted) return;

        context.Response.StatusCode = (int)statusCode;
        context.Response.ContentType = "application/json";

        var error = new ApiError(code, message, context.TraceIdentifier);
        await context.Response.WriteAsJsonAsync(error);
    }
}
