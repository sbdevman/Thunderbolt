using Microsoft.AspNetCore.SignalR;

namespace Thunderbolt.Api.Hubs;

/// <summary>
/// SignalR hub that streams real-time load test progress, worker status,
/// and cluster events to connected dashboard clients.
/// Clients join groups by test ID or the global "workers" feed.
/// All pushing is done server-side via <see cref="IHubContext{LoadTestHub}"/>
/// from the <see cref="SignalRBridgeActor"/>.
/// </summary>
public sealed class LoadTestHub : Hub
{
    /// <summary>
    /// Subscribe to real-time progress updates for a specific load test.
    /// </summary>
    public Task JoinTestGroup(string testId)
        => Groups.AddToGroupAsync(Context.ConnectionId, $"test-{testId}");

    /// <summary>
    /// Unsubscribe from a specific load test's progress updates.
    /// </summary>
    public Task LeaveTestGroup(string testId)
        => Groups.RemoveFromGroupAsync(Context.ConnectionId, $"test-{testId}");

    /// <summary>
    /// Subscribe to global worker status updates (heartbeats, join/leave).
    /// </summary>
    public Task JoinWorkerFeed()
        => Groups.AddToGroupAsync(Context.ConnectionId, "workers");

    /// <summary>
    /// Unsubscribe from global worker status updates.
    /// </summary>
    public Task LeaveWorkerFeed()
        => Groups.RemoveFromGroupAsync(Context.ConnectionId, "workers");

    /// <summary>
    /// Subscribe to the global dashboard feed (active test count changes, etc.).
    /// </summary>
    public Task JoinDashboardFeed()
        => Groups.AddToGroupAsync(Context.ConnectionId, "dashboard");

    /// <summary>
    /// Unsubscribe from the global dashboard feed.
    /// </summary>
    public Task LeaveDashboardFeed()
        => Groups.RemoveFromGroupAsync(Context.ConnectionId, "dashboard");
}

