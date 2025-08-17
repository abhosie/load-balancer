using System.Text.Json.Serialization;
using LoadBalancer.Core.Interfaces;

namespace LoadBalancer.Core.Models;

/// <summary>
/// Represents the lifecycle/health of a backend.
/// Up = can receive new connections
/// Down = unhealthy (eligible for health-driven promotion back to Up)
/// Draining = no new connections, existing may continue
/// Removed = explicitly removed from rotation; health checks do not auto-promote it to Up
/// </summary>
[JsonConverter(typeof(JsonStringEnumConverter))]
public enum BackendState { Up, Down, Draining, Removed }

/// <summary>
/// A single TCP backend endpoint with encapsulated state and connection counters.
/// State transitions are enforced via methods to keep invariants in one place
/// (e.g., when ActiveConnections reaches 0 and state is Draining -> transition to Removed).
/// </summary>
internal class Backend
{
    private readonly object _lock = new();

    /// <summary>
    /// Create a backend for the given host:port address.
    /// </summary>
    public Backend(string address)
    {
        if (string.IsNullOrWhiteSpace(address)) throw new ArgumentException("Address is required", nameof(address));
        Address = address;
    }

    /// <summary>
    /// Address in "host:port" format.
    /// </summary>
    public string Address { get; }

    /// <summary>
    /// Current state of the backend (string-serialized in Admin API responses).
    /// </summary>
    public BackendState State { get; private set; } = BackendState.Up;

    /// <summary>
    /// Best-effort count of active proxied connections.
    /// </summary>
    public int ActiveConnections { get; private set; } = 0;

    /// <summary>
    /// Timestamp of last health check.
    /// </summary>
    public DateTime LastCheck { get; private set; } = DateTime.MinValue;

    /// <summary>
    /// Mark backend as reachable/eligible for new connections.
    /// </summary>
    internal void MarkUp()
    {
        lock (_lock) { State = BackendState.Up; }
    }

    /// <summary>
    /// Mark backend as unreachable.
    /// </summary>
    internal void MarkDown()
    {
        lock (_lock) { State = BackendState.Down; }
    }

    /// <summary>
    /// Begin draining: stop assigning new connections but keep existing ones.
    /// </summary>
    internal void StartDrain()
    {
        lock (_lock)
        {
            State = BackendState.Draining;
            // If there are no active connections at the time draining starts,
            // transition directly to Removed.
            if (ActiveConnections == 0)
            {
                State = BackendState.Removed;
            }
        }
    }

    /// <summary>
    /// Explicitly remove from rotation; health checks won't auto-promote to Up.
    /// </summary>
    internal void MarkRemoved()
    {
        lock (_lock) { State = BackendState.Removed; }
    }

    /// <summary>
    /// Increment active connection counter (called by proxy on successful connect).
    /// </summary>
    internal void IncrementActive()
    {
        lock (_lock) { ActiveConnections++; }
    }

    /// <summary>
    /// Decrement active connection counter (called by proxy when a client disconnects).
    /// If draining and this was the last connection, flip to Removed.
    /// </summary>
    internal void DecrementActive()
    {
        lock (_lock)
        {
            ActiveConnections = Math.Max(0, ActiveConnections - 1);
            if (ActiveConnections == 0 && State == BackendState.Draining)
            {
                State = BackendState.Removed;
            }
        }
    }

    /// <summary>
    /// Update the last health check timestamp.
    /// </summary>
    internal void TouchCheck(DateTime? utcNow)
    {
        LastCheck = utcNow ?? DateTime.UtcNow;
    }

    /// <summary>
    /// Parse Address into (Host, Port).
    /// </summary>
    internal (string Host, int Port) Parse()
    {
        var parts = Address.Split(':');
        if (parts.Length != 2 || !int.TryParse(parts[1], out var port))
            throw new ArgumentException($"Invalid backend address: {Address}");
        return (parts[0], port);
    }
}
