using System.Text;
using System.Text.RegularExpressions;
using Akka.Actor;
using Akka.Event;
using Thunderbolt.Core.Messages;
using Thunderbolt.Core.Models;
using Thunderbolt.Core.Protocols;
using Thunderbolt.Scenarios.Extraction;
using Thunderbolt.Scenarios.Parsing;

namespace Thunderbolt.Engine.Actors;

/// <summary>
/// Lightweight actor representing a single virtual user executing scenario steps.
/// Iterates through parsed scenario steps, executing real protocol requests via IProtocolHandler.
/// </summary>
public sealed class VirtualUserActor : ReceiveActor, IWithTimers
{
    public ITimerScheduler Timers { get; set; } = null!;

    private readonly ILoggingAdapter _log = Context.GetLogger();
    private readonly string _virtualUserId;
    private readonly string _testId;
    private readonly string _workerId;
    private readonly string _tenantId;
    private readonly string _scenarioId;
    private readonly IActorRef _workerRef;
    private readonly IProtocolHandler _protocolHandler;
    private readonly string _scenarioDefinitionJson;

    private ScenarioDefinition? _scenario;
    private Dictionary<string, string> _variables = new();
    private int _currentStepIndex;
    private int _iteration;
    private bool _stopping;
    private DateTimeOffset _startedAt;

    private sealed record ExecuteNextStep;

    private static readonly Regex VariablePattern = new(@"\{\{(\w+)\}\}", RegexOptions.Compiled);

    public VirtualUserActor(
        string virtualUserId,
        string testId,
        string workerId,
        string tenantId,
        string scenarioId,
        IActorRef workerRef,
        IProtocolHandler protocolHandler,
        string scenarioDefinitionJson)
    {
        _virtualUserId = virtualUserId;
        _testId = testId;
        _workerId = workerId;
        _tenantId = tenantId;
        _scenarioId = scenarioId;
        _workerRef = workerRef;
        _protocolHandler = protocolHandler;
        _scenarioDefinitionJson = scenarioDefinitionJson;

        ReceiveAsync<ExecuteNextStep>(_ => ExecuteStepAsync());
        Receive<StopVirtualUserCommand>(_ => Stop());
    }

    protected override void PreStart()
    {
        _startedAt = DateTimeOffset.UtcNow;
        _log.Debug("VirtualUser {0} started for test {1}", _virtualUserId, _testId);

        try
        {
            var parser = new ScenarioParser();
            _scenario = parser.ParseJson(_scenarioDefinitionJson);

            // Build variable dictionary — start with scenario defaults
            _variables = new Dictionary<string, string>(_scenario.Variables);

            // If data feeder is present, pick a row for this VU
            if (_scenario.DataFeeder?.Data is { Count: > 0 } feedData)
            {
                var row = _scenario.DataFeeder.Strategy?.ToLowerInvariant() == "random"
                    ? feedData[Random.Shared.Next(feedData.Count)]
                    : feedData[Math.Abs(_virtualUserId.GetHashCode()) % feedData.Count];

                foreach (var kvp in row)
                {
                    _variables[kvp.Key] = kvp.Value?.ToString() ?? string.Empty;
                }
            }
        }
        catch (Exception ex)
        {
            _log.Error(ex, "VirtualUser {0} failed to parse scenario", _virtualUserId);
            Context.Stop(Self);
            return;
        }

        // Start executing immediately
        Self.Tell(new ExecuteNextStep());
    }

    protected override void PostStop()
    {
        var duration = DateTimeOffset.UtcNow - _startedAt;
        _log.Debug("VirtualUser {0} stopped after {1} iterations in {2}",
            _virtualUserId, _iteration, duration);
    }

    private async Task ExecuteStepAsync()
    {
        if (_stopping)
        {
            Context.Stop(Self);
            return;
        }

        if (_scenario == null || _scenario.Steps.Count == 0)
        {
            _log.Warning("VirtualUser {0} has no steps to execute", _virtualUserId);
            Context.Stop(Self);
            return;
        }

        _iteration++;

        var step = _scenario.Steps[_currentStepIndex];
        _currentStepIndex = (_currentStepIndex + 1) % _scenario.Steps.Count;

        try
        {
            var url = SubstituteVariables(step.Url);
            var body = step.Body != null ? SubstituteVariables(step.Body) : null;

            var headers = new Dictionary<string, string>();
            foreach (var h in step.Headers)
            {
                headers[h.Key] = SubstituteVariables(h.Value);
            }

            var timeout = step.TimeoutSeconds.HasValue
                ? TimeSpan.FromSeconds(step.TimeoutSeconds.Value)
                : TimeSpan.FromSeconds(30);

            var context = new RequestContext
            {
                Endpoint = url,
                Method = step.Method,
                Headers = headers,
                Body = body != null ? Encoding.UTF8.GetBytes(body) : null,
                ContentType = step.ContentType,
                Timeout = timeout,
                CancellationToken = CancellationToken.None
            };

            var result = await _protocolHandler.ExecuteAsync(context);

            // ── Step-level response validation ──────────────────────
            // Override the protocol handler's IsError based on scenario-defined
            // validation rules (expectedStatusCodes, successPattern, failurePattern).
            var isError = result.IsError;
            var errorMessage = result.ErrorMessage;

            if (!isError && step.ExpectedStatusCodes is { Count: > 0 })
            {
                if (!step.ExpectedStatusCodes.Contains(result.StatusCode))
                {
                    isError = true;
                    errorMessage = $"Unexpected status code {result.StatusCode} (expected: {string.Join(", ", step.ExpectedStatusCodes)})";
                }
            }

            var responseBodyText = result.ResponseBody != null
                ? Encoding.UTF8.GetString(result.ResponseBody)
                : string.Empty;

            if (!isError && step.FailurePattern is not null)
            {
                if (Regex.IsMatch(responseBodyText, step.FailurePattern, RegexOptions.Singleline))
                {
                    isError = true;
                    errorMessage = $"Response matched failure pattern: {step.FailurePattern}";
                }
            }

            if (!isError && step.SuccessPattern is not null)
            {
                if (!Regex.IsMatch(responseBodyText, step.SuccessPattern, RegexOptions.Singleline))
                {
                    isError = true;
                    errorMessage = $"Response did not match success pattern: {step.SuccessPattern}";
                }
            }

            // Apply extractors to capture values from the response into variables
            if (step.Extractors.Count > 0)
            {
                ApplyExtractors(step, result);
            }

            var metric = new MetricPoint
            {
                Timestamp = DateTimeOffset.UtcNow,
                TestId = _testId,
                ScenarioId = _scenarioId,
                TenantId = _tenantId,
                WorkerId = _workerId,
                Protocol = _scenario.Protocol,
                Endpoint = url,
                Method = step.Method,
                StatusCode = result.StatusCode,
                DurationMs = result.DurationMs,
                TtfbMs = result.TtfbMs,
                ConnectMs = result.ConnectMs,
                TlsMs = result.TlsMs,
                BytesSent = result.BytesSent,
                BytesReceived = result.BytesReceived,
                IsError = isError,
                ErrorMessage = errorMessage
            };

            _workerRef.Tell(new ReportMetricCommand(metric));

            // Schedule next step with think time from the step definition
            var thinkTime = step.ThinkTimeMs.HasValue
                ? TimeSpan.FromMilliseconds(step.ThinkTimeMs.Value)
                : TimeSpan.FromMilliseconds(100);

            Timers.StartSingleTimer("next-step", new ExecuteNextStep(), thinkTime);
        }
        catch (Exception ex)
        {
            _log.Warning(ex, "VirtualUser {0} step '{1}' failed at iteration {2}",
                _virtualUserId, step.Name, _iteration);

            var errorMetric = new MetricPoint
            {
                Timestamp = DateTimeOffset.UtcNow,
                TestId = _testId,
                ScenarioId = _scenarioId,
                TenantId = _tenantId,
                WorkerId = _workerId,
                Protocol = _scenario.Protocol,
                Endpoint = SubstituteVariables(step.Url),
                Method = step.Method,
                StatusCode = 0,
                DurationMs = 0,
                IsError = true,
                ErrorMessage = ex.Message
            };

            _workerRef.Tell(new ReportMetricCommand(errorMetric));

            // Continue on failure with a back-off delay
            Timers.StartSingleTimer("next-step", new ExecuteNextStep(), TimeSpan.FromMilliseconds(500));
        }
    }

    private string SubstituteVariables(string input)
    {
        return VariablePattern.Replace(input, match =>
        {
            var key = match.Groups[1].Value;
            return _variables.TryGetValue(key, out var value) ? value : match.Value;
        });
    }

    private void ApplyExtractors(StepDefinition step, ResponseResult result)
    {
        var extracted = ResponseExtractor.Extract(step.Extractors, result);

        foreach (var kvp in extracted)
        {
            _variables[kvp.Key] = kvp.Value;
            _log.Debug("VirtualUser {0} extracted '{1}' = '{2}' from step '{3}'",
                _virtualUserId, kvp.Key, kvp.Value, step.Name);
        }

        // Log warnings for extractors that didn't produce a result
        foreach (var extractor in step.Extractors)
        {
            if (!extracted.ContainsKey(extractor.Name))
            {
                _log.Warning("VirtualUser {0} extractor '{1}' found no match in step '{2}' — variable unchanged",
                    _virtualUserId, extractor.Name, step.Name);
            }
        }
    }

    private void Stop()
    {
        _stopping = true;
        _log.Debug("VirtualUser {0} received stop command", _virtualUserId);
    }
}
