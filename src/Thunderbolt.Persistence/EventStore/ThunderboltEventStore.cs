using Marten;
using Thunderbolt.Core.Events;

namespace Thunderbolt.Persistence.EventStore;

/// <summary>
/// Service for appending events to Marten event streams and querying aggregates.
/// </summary>
public sealed class ThunderboltEventStore
{
    private readonly IDocumentStore _store;

    public ThunderboltEventStore(IDocumentStore store)
    {
        _store = store;
    }

    /// <summary>
    /// Append events to a stream, creating it if it doesn't exist.
    /// </summary>
    public async Task AppendEventsAsync(
        string streamId,
        string tenantId,
        IReadOnlyList<IThunderboltEvent> events,
        CancellationToken ct = default)
    {
        await using var session = _store.LightweightSession(tenantId);
        session.Events.Append(streamId, events.ToArray());
        await session.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Append events with expected version for optimistic concurrency.
    /// </summary>
    public async Task AppendEventsAsync(
        string streamId,
        string tenantId,
        long expectedVersion,
        IReadOnlyList<IThunderboltEvent> events,
        CancellationToken ct = default)
    {
        await using var session = _store.LightweightSession(tenantId);
        session.Events.Append(streamId, expectedVersion, events.ToArray());
        await session.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Load an aggregate by replaying events from the stream.
    /// </summary>
    public async Task<T?> AggregateStreamAsync<T>(
        string streamId,
        string tenantId,
        CancellationToken ct = default) where T : class
    {
        await using var session = _store.QuerySession(tenantId);
        return await session.Events.AggregateStreamAsync<T>(streamId, token: ct);
    }

    /// <summary>
    /// Fetch all events for a stream.
    /// </summary>
    public async Task<IReadOnlyList<Marten.Events.IEvent>> FetchStreamAsync(
        string streamId,
        string tenantId,
        CancellationToken ct = default)
    {
        await using var session = _store.QuerySession(tenantId);
        return await session.Events.FetchStreamAsync(streamId, token: ct);
    }

    /// <summary>
    /// Query a projected read model by ID.
    /// </summary>
    public async Task<T?> LoadAsync<T>(
        Guid id,
        string tenantId,
        CancellationToken ct = default) where T : class
    {
        await using var session = _store.QuerySession(tenantId);
        return await session.LoadAsync<T>(id, ct);
    }

    /// <summary>
    /// Query projected read models with LINQ.
    /// </summary>
    public async Task<IReadOnlyList<T>> QueryAsync<T>(
        string tenantId,
        Func<IQueryable<T>, IQueryable<T>>? filter = null,
        CancellationToken ct = default) where T : class
    {
        await using var session = _store.QuerySession(tenantId);
        IQueryable<T> query = session.Query<T>();
        if (filter != null)
        {
            query = filter(query);
        }
        return await query.ToListAsync(ct);
    }
}
