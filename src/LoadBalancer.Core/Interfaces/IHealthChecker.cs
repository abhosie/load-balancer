namespace LoadBalancer.Core.Interfaces;

/// <summary>
/// Periodically probes backends to keep their Up/Down status fresh.
/// Implementations should be idempotent on Dispose and safe to Start once.
/// </summary>
public interface IHealthChecker : IDisposable
{
    /// <summary>
    /// Starts periodic health checks.
    /// </summary>
    void Start();
}
