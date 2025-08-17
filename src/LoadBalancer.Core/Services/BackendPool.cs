using LoadBalancer.Core.Interfaces;
using LoadBalancer.Core.Models;

namespace LoadBalancer.Core.Services;

/// <summary>
/// Thread-safe backend pool with round-robin selection.
/// Implements three narrow interfaces to reduce coupling:
/// - <see cref="IBackendProxy"/>: data-plane selection and connection notifications
/// - <see cref="IBackendAdmin"/>: admin-plane re-add/remove from rotation
/// - <see cref="IBackendHealthCheck"/>: health-plane Up/Down/Touch updates
/// </summary>
    public class BackendPool : IBackendProxy, IBackendAdmin, IBackendHealthCheck
{
    private readonly List<Backend> _backends;
    private int _currentIndex = -1;
    private readonly object _lock = new();

    /// <summary>
    /// Initialize the pool from configured addresses.
    /// New backends start Up by default; HealthChecker will mark Down if unreachable.
    /// </summary>
    public BackendPool(IEnumerable<string> backendAddresses)
    {
        _backends = backendAddresses.Select(a => new Backend(a)).ToList();
    }

    /// <summary>
    /// IBackendView operation.
    /// Snapshot of backends. Returns a copy to avoid external mutation.
    /// </summary>
    public IReadOnlyList<BackendSnapshot> Backends
    {
        get
        {
            lock (_lock)
            {
                return _backends.Select(b =>
                {
                    var (host, port) = b.Parse();
                    var ep = new BackendEndpoint(b.Address, host, port);
                    return new BackendSnapshot(ep, b.State, b.ActiveConnections, b.LastCheck);
                }).ToList();
            }
        }
    }

    /// <summary>
    /// IBackendProxy operation.
    /// Returns the next Up backend in round-robin order. Returns null if none available.
    /// Backends marked Draining or Removed are skipped for new connections.
    /// Uses a simple index into the filtered list to keep assignment balanced.
    /// </summary>
    public BackendEndpoint? GetNextBackend()
    {
        lock (_lock)
        {
            var up = _backends.Where(b => b.State == BackendState.Up).ToList();
            if (up.Count == 0) return null;
            _currentIndex = (_currentIndex + 1) % up.Count;
            var picked = up[_currentIndex];
            var (host, port) = picked.Parse();
            return new BackendEndpoint(picked.Address, host, port);
        }
    }

    /// <summary>
    /// IBackendProxy operation.
    /// Notifies the pool that a new connection to the backend has started.
    /// Increments the active connection counter. No-op if the address is unknown.
    /// </summary>
    /// <param name="address">Backend address (e.g. host:port).</param>
    public void NotifyConnectionStart(string address)
    {
        lock (_lock)
        {
            var b = _backends.FirstOrDefault(x => x.Address == address);
            b?.IncrementActive();
        }
    }

    /// <summary>
    /// IBackendProxy operation.
    /// Notifies the pool that a connection to the backend has ended.
    /// Decrements the active connection counter. No-op if the address is unknown.
    /// </summary>
    /// <param name="address">Backend address (e.g. host:port).</param>
    public void NotifyConnectionEnd(string address)
    {
        lock (_lock)
        {
            var b = _backends.FirstOrDefault(x => x.Address == address);
            b?.DecrementActive();
        }
    }

    /// <summary>
    /// IBackendAdmin operation.
    /// Starts draining the backend for removal from rotation.
    /// </summary>
    public void RemoveFromRotation(string address)
    {
        lock (_lock)
        {
            var b = _backends.FirstOrDefault(x => x.Address == address);
            b?.StartDrain();
        }
    }

    /// <summary>
    /// IBackendAdmin operation.
    /// Re-add an existing backend by setting it Down; health may promote later.
    /// Does nothing if the address is unknown (no dynamic adds via admin).
    /// </summary>
    public void AddToRotation(string address)
    {
        lock (_lock)
        {
            var existing = _backends.FirstOrDefault(b => b.Address == address);
            if (existing is not null)
            {
                // Re-add: cancel draining/removed by setting to Down; health may promote to Up
                existing.MarkDown();
                return;
            }
            // Unknown address: ignore (admin cannot create new backends)
        }
    }

    /// <summary>
    /// IBackendHealthCheck operation.
    /// Mark a known backend Up unless it's currently Draining or Removed.
    /// No-op if the address is unknown or ineligible for promotion.
    /// </summary>
    /// <param name="address">Backend address (e.g. host:port).</param>
    public void MarkUp(string address)
    {
        lock (_lock)
        {
            var b = _backends.FirstOrDefault(x => x.Address == address);
            if (b is null) return;
            if (b.State is BackendState.Draining or BackendState.Removed) return;
            b.MarkUp();
        }
    }

    /// <summary>
    /// IBackendHealthCheck operation.
    /// Mark a known backend Down (unless it's already Removed).
    /// No-op if the address is unknown or in the Removed state.
    /// </summary>
    /// <param name="address">Backend address (e.g. host:port).</param>
    public void MarkDown(string address)
    {
        lock (_lock)
        {
            var b = _backends.FirstOrDefault(x => x.Address == address);
            if (b is null) return;
            if (b.State == BackendState.Removed) return;
            b.MarkDown();
        }
    }

    /// <summary>
    /// IBackendHealthCheck operation.
    /// Records the most recent health check time for a backend.
    /// No-op if the address is unknown.
    /// </summary>
    /// <param name="address">Backend address (e.g. host:port).</param>
    /// <param name="utcNow">Optional timestamp (UTC). If null, the callee chooses the current time.</param>
    public void Touch(string address, DateTime? utcNow = null)
    {
        lock (_lock)
        {
            var b = _backends.FirstOrDefault(x => x.Address == address);
            if (b is null) return;
            b.TouchCheck(utcNow);
        }
    }
}
