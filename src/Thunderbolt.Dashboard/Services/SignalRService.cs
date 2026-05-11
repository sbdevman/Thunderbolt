using Microsoft.AspNetCore.SignalR.Client;

namespace Thunderbolt.Dashboard.Services;

/// <summary>
/// Manages a SignalR connection to the Thunderbolt API hub.
/// Provides real-time test progress, worker status, and dashboard events
/// to Blazor components via C# events.
/// </summary>
public sealed class SignalRService : IAsyncDisposable
{
    private readonly HubConnection _hub;
    private readonly ILogger<SignalRService> _logger;

    /// <summary>Fired when a test's live progress is updated.</summary>
    public event Action<TestProgressHubMessage>? OnTestProgress;

    /// <summary>Fired when a worker's status changes (online, offline, heartbeat).</summary>
    public event Action<WorkerStatusHubMessage>? OnWorkerStatus;

    /// <summary>Fired when the connection state changes.</summary>
    public event Action<HubConnectionState>? OnConnectionStateChanged;

    public HubConnectionState State => _hub.State;

    public SignalRService(string hubUrl, ILogger<SignalRService> logger)
    {
        _logger = logger;

        _hub = new HubConnectionBuilder()
            .WithUrl(hubUrl)
            .WithAutomaticReconnect([
                TimeSpan.Zero,
                TimeSpan.FromSeconds(2),
                TimeSpan.FromSeconds(5),
                TimeSpan.FromSeconds(10),
                TimeSpan.FromSeconds(30)
            ])
            .Build();

        _hub.On<TestProgressHubMessage>("TestProgressUpdated", msg =>
        {
            OnTestProgress?.Invoke(msg);
        });

        _hub.On<WorkerStatusHubMessage>("WorkerStatusUpdated", msg =>
        {
            OnWorkerStatus?.Invoke(msg);
        });

        _hub.Reconnecting += _ =>
        {
            _logger.LogWarning("SignalR reconnecting...");
            OnConnectionStateChanged?.Invoke(HubConnectionState.Reconnecting);
            return Task.CompletedTask;
        };

        _hub.Reconnected += _ =>
        {
            _logger.LogInformation("SignalR reconnected");
            OnConnectionStateChanged?.Invoke(HubConnectionState.Connected);
            return Task.CompletedTask;
        };

        _hub.Closed += ex =>
        {
            if (ex is not null)
                _logger.LogError(ex, "SignalR connection closed with error");
            else
                _logger.LogInformation("SignalR connection closed");
            OnConnectionStateChanged?.Invoke(HubConnectionState.Disconnected);
            return Task.CompletedTask;
        };
    }

    /// <summary>
    /// Starts the SignalR connection if not already connected.
    /// </summary>
    public async Task EnsureConnectedAsync()
    {
        if (_hub.State == HubConnectionState.Disconnected)
        {
            try
            {
                await _hub.StartAsync();
                _logger.LogInformation("SignalR connected to hub");
                OnConnectionStateChanged?.Invoke(HubConnectionState.Connected);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to connect to SignalR hub");
            }
        }
    }

    /// <summary>Subscribe to real-time updates for a specific test.</summary>
    public async Task JoinTestGroupAsync(string testId)
    {
        await EnsureConnectedAsync();
        if (_hub.State == HubConnectionState.Connected)
            await _hub.InvokeAsync("JoinTestGroup", testId);
    }

    /// <summary>Unsubscribe from a specific test's updates.</summary>
    public async Task LeaveTestGroupAsync(string testId)
    {
        if (_hub.State == HubConnectionState.Connected)
            await _hub.InvokeAsync("LeaveTestGroup", testId);
    }

    /// <summary>Subscribe to worker status feed.</summary>
    public async Task JoinWorkerFeedAsync()
    {
        await EnsureConnectedAsync();
        if (_hub.State == HubConnectionState.Connected)
            await _hub.InvokeAsync("JoinWorkerFeed");
    }

    /// <summary>Unsubscribe from worker status feed.</summary>
    public async Task LeaveWorkerFeedAsync()
    {
        if (_hub.State == HubConnectionState.Connected)
            await _hub.InvokeAsync("LeaveWorkerFeed");
    }

    /// <summary>Subscribe to the global dashboard feed.</summary>
    public async Task JoinDashboardFeedAsync()
    {
        await EnsureConnectedAsync();
        if (_hub.State == HubConnectionState.Connected)
            await _hub.InvokeAsync("JoinDashboardFeed");
    }

    /// <summary>Unsubscribe from the global dashboard feed.</summary>
    public async Task LeaveDashboardFeedAsync()
    {
        if (_hub.State == HubConnectionState.Connected)
            await _hub.InvokeAsync("LeaveDashboardFeed");
    }

    public async ValueTask DisposeAsync()
    {
        await _hub.DisposeAsync();
    }
}

