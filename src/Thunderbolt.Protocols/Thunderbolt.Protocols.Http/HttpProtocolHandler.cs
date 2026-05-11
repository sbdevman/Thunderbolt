using System.Diagnostics;
using System.Net.Security;
using Thunderbolt.Core.Models;
using Thunderbolt.Core.Protocols;

namespace Thunderbolt.Protocols.Http;

/// <summary>
/// High-performance HTTP/HTTPS protocol handler using SocketsHttpHandler
/// with connection pooling, HTTP/2, and detailed timing metrics.
/// </summary>
public sealed class HttpProtocolHandler : IProtocolHandler
{
    private HttpClient _client = null!;
    private ProtocolConfiguration _config = null!;

    public string ProtocolName => "http";

    public Task InitializeAsync(ProtocolConfiguration configuration, CancellationToken ct = default)
    {
        _config = configuration;

        var handler = new SocketsHttpHandler
        {
            MaxConnectionsPerServer = configuration.MaxConcurrentConnections,
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            PooledConnectionIdleTimeout = TimeSpan.FromMinutes(2),
            EnableMultipleHttp2Connections = true,
            ConnectTimeout = TimeSpan.FromSeconds(10),
            AutomaticDecompression = System.Net.DecompressionMethods.All
        };

        if (!configuration.ValidateCertificates)
        {
#pragma warning disable CA5359 // Do not disable certificate validation — intentional for load testing against self-signed targets
            handler.SslOptions = new SslClientAuthenticationOptions
            {
                RemoteCertificateValidationCallback = (_, _, _, _) => true
            };
#pragma warning restore CA5359
        }

        _client = new HttpClient(handler)
        {
            Timeout = configuration.DefaultTimeout,
            DefaultRequestVersion = new Version(2, 0),
            DefaultVersionPolicy = HttpVersionPolicy.RequestVersionOrLower
        };

        if (!string.IsNullOrEmpty(configuration.BaseUrl))
        {
            _client.BaseAddress = new Uri(configuration.BaseUrl);
        }

        foreach (var header in configuration.DefaultHeaders)
        {
            _client.DefaultRequestHeaders.TryAddWithoutValidation(header.Key, header.Value);
        }

        return Task.CompletedTask;
    }

    public async Task<ResponseResult> ExecuteAsync(RequestContext context, CancellationToken ct = default)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct, context.CancellationToken);

        var request = BuildRequest(context);
        var overallSw = Stopwatch.StartNew();
        double connectMs = 0;
        double tlsMs = 0;
        double ttfbMs = 0;

        try
        {
            var response = await _client.SendAsync(request,
                HttpCompletionOption.ResponseHeadersRead, cts.Token);

            ttfbMs = overallSw.Elapsed.TotalMilliseconds;

            // Read the entire response body to measure transfer time
            var body = await response.Content.ReadAsByteArrayAsync(cts.Token);
            overallSw.Stop();

            var requestBodyLength = context.Body?.LongLength ?? 0;

            return new ResponseResult
            {
                StatusCode = (int)response.StatusCode,
                DurationMs = overallSw.Elapsed.TotalMilliseconds,
                TtfbMs = ttfbMs,
                ConnectMs = connectMs,
                TlsMs = tlsMs,
                BytesSent = requestBodyLength,
                BytesReceived = body.LongLength,
                IsError = !response.IsSuccessStatusCode,
                ErrorMessage = response.IsSuccessStatusCode ? null : response.ReasonPhrase,
                ResponseBody = body,
                ResponseHeaders = response.Headers
                    .ToDictionary(h => h.Key, h => string.Join(", ", h.Value))
            };
        }
        catch (TaskCanceledException) when (cts.IsCancellationRequested)
        {
            overallSw.Stop();
            return new ResponseResult
            {
                StatusCode = 0,
                DurationMs = overallSw.Elapsed.TotalMilliseconds,
                IsError = true,
                ErrorMessage = "Request cancelled"
            };
        }
        catch (HttpRequestException ex)
        {
            overallSw.Stop();
            return new ResponseResult
            {
                StatusCode = 0,
                DurationMs = overallSw.Elapsed.TotalMilliseconds,
                IsError = true,
                ErrorMessage = $"HTTP error: {ex.Message}"
            };
        }
    }

    private static HttpRequestMessage BuildRequest(RequestContext context)
    {
        var method = context.Method.ToUpperInvariant() switch
        {
            "GET" => HttpMethod.Get,
            "POST" => HttpMethod.Post,
            "PUT" => HttpMethod.Put,
            "DELETE" => HttpMethod.Delete,
            "PATCH" => HttpMethod.Patch,
            "HEAD" => HttpMethod.Head,
            "OPTIONS" => HttpMethod.Options,
            _ => new HttpMethod(context.Method)
        };

        var request = new HttpRequestMessage(method, context.Endpoint);

        foreach (var header in context.Headers)
        {
            request.Headers.TryAddWithoutValidation(header.Key, header.Value);
        }

        if (context.Body != null)
        {
            request.Content = new ByteArrayContent(context.Body);
            if (context.ContentType != null)
            {
                request.Content.Headers.ContentType =
                    System.Net.Http.Headers.MediaTypeHeaderValue.Parse(context.ContentType);
            }
        }

        return request;
    }

    public ValueTask DisposeAsync()
    {
        _client.Dispose();
        return ValueTask.CompletedTask;
    }
}

/// <summary>
/// HTTP protocol plugin registration.
/// </summary>
public sealed class HttpProtocolPlugin : IProtocolPlugin
{
    public string ProtocolName => "http";
    public string Description => "HTTP/HTTPS protocol handler with HTTP/2 support";
    public string Version => "1.0.0";
    public ProtocolType ProtocolType => ProtocolType.Http;

    public IProtocolHandler CreateHandler() => new HttpProtocolHandler();
    public IEnumerable<Type> GetStepTypes() => [];
    public Task InitializeAsync(CancellationToken ct = default) => Task.CompletedTask;
    public Task ShutdownAsync(CancellationToken ct = default) => Task.CompletedTask;
}
