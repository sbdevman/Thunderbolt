using Akka.Actor;
using Akka.Hosting;
using Akka.Pattern;
using Marten;
using Thunderbolt.Api.Contracts;
using Thunderbolt.Core.Events;
using Thunderbolt.Core.Messages;
using Thunderbolt.Core.Tenancy;
using Thunderbolt.Engine.Actors;
using Thunderbolt.Persistence.Projections;

namespace Thunderbolt.Api.Endpoints;

public static class LoadTestEndpoints
{
    public static RouteGroupBuilder MapLoadTestEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/v1/tests")
            .WithTags("Load Tests")
            .RequireAuthorization();

        group.MapPost("/", CreateLoadTest)
            .WithName("CreateLoadTest")
            .Produces<LoadTestResponse>(StatusCodes.Status201Created)
            .Produces<ApiError>(StatusCodes.Status400BadRequest);

        group.MapGet("/", ListLoadTests)
            .WithName("ListLoadTests")
            .Produces<PagedResponse<LoadTestResponse>>();

        group.MapGet("/{testId}", GetLoadTest)
            .WithName("GetLoadTest")
            .Produces<LoadTestResponse>()
            .Produces(StatusCodes.Status404NotFound);

        group.MapGet("/{testId}/status", GetTestLiveStatus)
            .WithName("GetTestLiveStatus")
            .Produces<TestStatusLiveResponse>()
            .Produces(StatusCodes.Status404NotFound);

        group.MapPost("/{testId}/stop", StopLoadTest)
            .WithName("StopLoadTest")
            .Produces(StatusCodes.Status202Accepted);

        group.MapDelete("/{testId}", CancelLoadTest)
            .WithName("CancelLoadTest")
            .Produces(StatusCodes.Status202Accepted);

        return group;
    }

    private static async Task<IResult> CreateLoadTest(
        CreateLoadTestRequest request,
        ITenantContext tenantContext,
        IRequiredActor<CoordinatorActor> coordinatorProvider,
        IDocumentStore store,
        CancellationToken ct)
    {
        if (!tenantContext.IsResolved)
            return Results.BadRequest(new ApiError("TENANT_REQUIRED", "Tenant context not resolved"));

        if (string.IsNullOrWhiteSpace(request.TestName))
            return Results.BadRequest(new ApiError("VALIDATION_ERROR", "TestName is required"));

        // Load scenario definition from the store
        await using var querySession = store.QuerySession(tenantContext.TenantId);
        var scenario = await querySession.Query<ScenarioReadModel>()
            .FirstOrDefaultAsync(x => x.Id == request.ScenarioId && !x.IsDeleted, ct);

        if (scenario is null)
        {
            return Results.BadRequest(new ApiError("SCENARIO_NOT_FOUND",
                $"Scenario {request.ScenarioId} not found"));
        }

        var testId = Guid.NewGuid().ToString("N");
        var coordinator = coordinatorProvider.ActorRef;

        // Append domain event via Marten
        await using var session = store.LightweightSession(tenantContext.TenantId);
        session.Events.StartStream(testId, new LoadTestCreated(
            testId, request.ScenarioId, tenantContext.TenantId,
            request.TestName, request.Description ?? string.Empty,
            DateTimeOffset.UtcNow));
        await session.SaveChangesAsync(ct);

        // Ask coordinator to start the test and wait for acknowledgement
        int workerCount = 0;
        int targetVUs = 0;
        try
        {
            var ack = await coordinator.Ask<CommandAck>(
                new StartLoadTestCommand(
                    testId, request.ScenarioId, tenantContext.TenantId,
                    request.TestName, request.Description ?? string.Empty,
                    scenario.DefinitionJson),
                TimeSpan.FromSeconds(15), ct);

            if (!ack.Success)
            {
                // Persist failure event so the projection updates
                await using var failSession = store.LightweightSession(tenantContext.TenantId);
                failSession.Events.Append(testId, new LoadTestFailed(
                    testId, tenantContext.TenantId,
                    ack.ErrorMessage ?? "Coordinator rejected the command",
                    null, DateTimeOffset.UtcNow));
                await failSession.SaveChangesAsync(ct);

                return Results.UnprocessableEntity(new ApiError("TEST_START_FAILED",
                    ack.ErrorMessage ?? "Failed to start load test"));
            }

            // Persist lifecycle events so the Marten projection transitions
            // from Created → Initializing → Running
            // Query coordinator for the actual worker/VU counts it assigned
            try
            {
                var status = await coordinator.Ask<TestStatusResponse>(
                    new GetTestStatusQuery(testId, tenantContext.TenantId),
                    TimeSpan.FromSeconds(5), ct);
                workerCount = status.ActiveWorkers;
                targetVUs = status.ActiveVirtualUsers;
            }
            catch
            {
                // Fallback — will be corrected when test completes
            }

            await using var startSession = store.LightweightSession(tenantContext.TenantId);
            startSession.Events.Append(testId,
                new LoadTestInitializing(testId, tenantContext.TenantId, workerCount, DateTimeOffset.UtcNow),
                new LoadTestStarted(testId, tenantContext.TenantId, workerCount, targetVUs, DateTimeOffset.UtcNow));
            await startSession.SaveChangesAsync(ct);
        }
        catch (Exception ex) when (ex is TimeoutException or TaskCanceledException or AskTimeoutException)
        {
            // Persist failure event on timeout
            await using var failSession = store.LightweightSession(tenantContext.TenantId);
            failSession.Events.Append(testId, new LoadTestFailed(
                testId, tenantContext.TenantId,
                "Coordinator did not respond in time",
                ex.Message, DateTimeOffset.UtcNow));
            await failSession.SaveChangesAsync(ct);

            return Results.UnprocessableEntity(new ApiError("TEST_START_TIMEOUT",
                "Coordinator did not respond in time"));
        }

        var response = new LoadTestResponse(
            testId, request.ScenarioId, request.TestName,
            request.Description ?? string.Empty, "Running",
            DateTimeOffset.UtcNow, DateTimeOffset.UtcNow, null,
            workerCount, targetVUs, 0, 0, null, null, null);

        return Results.Created($"/api/v1/tests/{testId}", response);
    }

    private static async Task<IResult> ListLoadTests(
        ITenantContext tenantContext,
        IDocumentStore store,
        int page = 1,
        int pageSize = 20,
        CancellationToken ct = default)
    {
        if (!tenantContext.IsResolved)
            return Results.BadRequest(new ApiError("TENANT_REQUIRED", "Tenant context not resolved"));

        pageSize = Math.Clamp(pageSize, 1, 100);
        page = Math.Max(page, 1);

        await using var session = store.QuerySession(tenantContext.TenantId);

        var query = session.Query<LoadTestSummary>()
            .Where(x => x.TenantId == tenantContext.TenantId);

        var totalCount = await query.CountAsync(ct);
        var items = await query
            .OrderByDescending(x => x.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(ct);

        var mapped = items.Select(MapToResponse).ToList();
        return Results.Ok(new PagedResponse<LoadTestResponse>(mapped, page, pageSize, totalCount));
    }

    private static async Task<IResult> GetLoadTest(
        string testId,
        ITenantContext tenantContext,
        IDocumentStore store,
        CancellationToken ct)
    {
        if (!tenantContext.IsResolved)
            return Results.BadRequest(new ApiError("TENANT_REQUIRED", "Tenant context not resolved"));

        await using var session = store.QuerySession(tenantContext.TenantId);
        var summary = await session.Query<LoadTestSummary>()
            .FirstOrDefaultAsync(x => x.Id == testId, ct);

        if (summary is null)
            return Results.NotFound(new ApiError("NOT_FOUND", $"Test {testId} not found"));

        return Results.Ok(MapToResponse(summary));
    }

    private static async Task<IResult> GetTestLiveStatus(
        string testId,
        ITenantContext tenantContext,
        IRequiredActor<CoordinatorActor> coordinatorProvider,
        CancellationToken ct)
    {
        if (!tenantContext.IsResolved)
            return Results.BadRequest(new ApiError("TENANT_REQUIRED", "Tenant context not resolved"));

        var coordinator = coordinatorProvider.ActorRef;
        var status = await coordinator.Ask<TestStatusResponse>(
            new GetTestStatusQuery(testId, tenantContext.TenantId),
            TimeSpan.FromSeconds(10),
            ct);

        var m = status.LatestMetrics;
        var errorRate = status.TotalRequests > 0
            ? (double)status.TotalErrors / status.TotalRequests * 100.0
            : 0.0;

        return Results.Ok(new TestStatusLiveResponse(
            status.TestId,
            status.Status.ToString(),
            status.ActiveWorkers,
            status.ActiveVirtualUsers,
            status.TotalRequests,
            status.TotalErrors,
            m?.RequestsPerSecond ?? status.LatestMetrics?.RequestsPerSecond,
            status.Elapsed?.TotalSeconds,
            AvgMs: m?.AvgMs ?? 0,
            MinMs: m?.MinMs ?? 0,
            MaxMs: m?.MaxMs ?? 0,
            P50Ms: m?.P50Ms ?? 0,
            P75Ms: m?.P75Ms ?? 0,
            P90Ms: m?.P90Ms ?? 0,
            P95Ms: m?.P95Ms ?? 0,
            P99Ms: m?.P99Ms ?? 0,
            ErrorRate: errorRate));
    }

    private static async Task<IResult> StopLoadTest(
        string testId,
        StopLoadTestRequest request,
        ITenantContext tenantContext,
        IRequiredActor<CoordinatorActor> coordinatorProvider,
        IDocumentStore store,
        CancellationToken ct)
    {
        if (!tenantContext.IsResolved)
            return Results.BadRequest(new ApiError("TENANT_REQUIRED", "Tenant context not resolved"));

        var coordinator = coordinatorProvider.ActorRef;

        // Capture the current counts + metrics BEFORE telling coordinator to stop
        // (the stop command removes the test from active tracking)
        long totalRequests = 0;
        long totalErrors = 0;
        TimeSpan duration = TimeSpan.Zero;
        int workerCount = 0;
        int targetVUs = 0;
        double avgMs = 0, minMs = 0, maxMs = 0;
        double p50Ms = 0, p75Ms = 0, p90Ms = 0, p95Ms = 0, p99Ms = 0;
        double rps = 0;
        long bytesSent = 0, bytesReceived = 0;

        try
        {
            var status = await coordinator.Ask<TestStatusResponse>(
                new GetTestStatusQuery(testId, tenantContext.TenantId),
                TimeSpan.FromSeconds(5), ct);

            totalRequests = status.TotalRequests;
            totalErrors = status.TotalErrors;
            duration = status.Elapsed ?? TimeSpan.Zero;
            workerCount = status.ActiveWorkers;
            targetVUs = status.ActiveVirtualUsers;

            if (status.LatestMetrics is { } m)
            {
                avgMs = m.AvgMs;
                minMs = m.MinMs;
                maxMs = m.MaxMs;
                p50Ms = m.P50Ms;
                p75Ms = m.P75Ms;
                p90Ms = m.P90Ms;
                p95Ms = m.P95Ms;
                p99Ms = m.P99Ms;
                rps = m.RequestsPerSecond;
                bytesSent = m.BytesSent;
                bytesReceived = m.BytesReceived;
            }
        }
        catch
        {
            // Non-critical — will record with zeros
        }

        // Persist the stopping event to the event store
        await using var session = store.LightweightSession(tenantContext.TenantId);
        session.Events.Append(testId, new LoadTestStopping(
            testId, tenantContext.TenantId,
            $"Stopped by {request.StoppedBy ?? "api-user"}",
            DateTimeOffset.UtcNow));
        await session.SaveChangesAsync(ct);

        // Tell coordinator to stop the test (fire-and-forget)
        coordinator.Tell(new StopLoadTestCommand(
            testId, tenantContext.TenantId, request.StoppedBy ?? "api-user"));

        // Persist the completion event with the captured final counts + metrics
        try
        {
            await using var completeSession = store.LightweightSession(tenantContext.TenantId);
            completeSession.Events.Append(testId, new LoadTestCompleted(
                testId, tenantContext.TenantId,
                duration,
                totalRequests,
                totalErrors,
                false, // Assertions — evaluated post-test
                DateTimeOffset.UtcNow,
                WorkerCount: workerCount,
                TargetVirtualUsers: targetVUs,
                AvgMs: avgMs,
                MinMs: minMs,
                MaxMs: maxMs,
                P50Ms: p50Ms,
                P75Ms: p75Ms,
                P90Ms: p90Ms,
                P95Ms: p95Ms,
                P99Ms: p99Ms,
                RequestsPerSecond: rps,
                BytesSent: bytesSent,
                BytesReceived: bytesReceived));
            await completeSession.SaveChangesAsync(ct);
        }
        catch
        {
            // Non-critical — the test will still be in Stopping state in Marten
        }

        return Results.Accepted();
    }

    private static async Task<IResult> CancelLoadTest(
        string testId,
        ITenantContext tenantContext,
        IRequiredActor<CoordinatorActor> coordinatorProvider,
        IDocumentStore store,
        CancellationToken ct)
    {
        if (!tenantContext.IsResolved)
            return Results.BadRequest(new ApiError("TENANT_REQUIRED", "Tenant context not resolved"));

        // Get the current counts + metrics before cancelling (so we capture what ran so far)
        var coordinator = coordinatorProvider.ActorRef;
        long totalRequests = 0;
        long totalErrors = 0;
        TimeSpan duration = TimeSpan.Zero;
        int workerCount = 0;
        int targetVUs = 0;
        double avgMs = 0, minMs = 0, maxMs = 0;
        double p50Ms = 0, p75Ms = 0, p90Ms = 0, p95Ms = 0, p99Ms = 0;
        double rps = 0;
        long bytesSent = 0, bytesReceived = 0;

        try
        {
            var status = await coordinator.Ask<TestStatusResponse>(
                new GetTestStatusQuery(testId, tenantContext.TenantId),
                TimeSpan.FromSeconds(5), ct);

            totalRequests = status.TotalRequests;
            totalErrors = status.TotalErrors;
            duration = status.Elapsed ?? TimeSpan.Zero;
            workerCount = status.ActiveWorkers;
            targetVUs = status.ActiveVirtualUsers;

            if (status.LatestMetrics is { } m)
            {
                avgMs = m.AvgMs;
                minMs = m.MinMs;
                maxMs = m.MaxMs;
                p50Ms = m.P50Ms;
                p75Ms = m.P75Ms;
                p90Ms = m.P90Ms;
                p95Ms = m.P95Ms;
                p99Ms = m.P99Ms;
                rps = m.RequestsPerSecond;
                bytesSent = m.BytesSent;
                bytesReceived = m.BytesReceived;
            }
        }
        catch
        {
            // Non-critical — will record with zeros
        }

        // Persist the cancelled event (with completion data) to the event store
        await using var session = store.LightweightSession(tenantContext.TenantId);

        // First persist a completion snapshot so the projection has the final counts + metrics
        if (totalRequests > 0)
        {
            session.Events.Append(testId, new LoadTestCompleted(
                testId, tenantContext.TenantId,
                duration, totalRequests, totalErrors,
                false, DateTimeOffset.UtcNow,
                WorkerCount: workerCount,
                TargetVirtualUsers: targetVUs,
                AvgMs: avgMs,
                MinMs: minMs,
                MaxMs: maxMs,
                P50Ms: p50Ms,
                P75Ms: p75Ms,
                P90Ms: p90Ms,
                P95Ms: p95Ms,
                P99Ms: p99Ms,
                RequestsPerSecond: rps,
                BytesSent: bytesSent,
                BytesReceived: bytesReceived));
        }

        session.Events.Append(testId, new LoadTestCancelled(
            testId, tenantContext.TenantId, "api-user",
            DateTimeOffset.UtcNow));
        await session.SaveChangesAsync(ct);

        coordinator.Tell(new CancelLoadTestCommand(
            testId, tenantContext.TenantId, "api-user"));

        return Results.Accepted();
    }

    private static LoadTestResponse MapToResponse(LoadTestSummary s) => new(
        s.Id,
        s.ScenarioId,
        s.TestName,
        s.Description,
        s.Status.ToString(),
        s.CreatedAt,
        s.StartedAt,
        s.CompletedAt,
        s.WorkerCount,
        s.TargetVirtualUsers,
        s.TotalRequests,
        s.TotalErrors,
        s.AssertionsPassed,
        s.DurationSeconds,
        s.FailureReason,
        s.AvgMs,
        s.MinMs,
        s.MaxMs,
        s.P50Ms,
        s.P75Ms,
        s.P90Ms,
        s.P95Ms,
        s.P99Ms,
        s.RequestsPerSecond,
        s.BytesSent,
        s.BytesReceived);
}
