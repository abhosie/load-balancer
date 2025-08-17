namespace LoadBalancer.Core.Interfaces;

/// <summary>
/// TCP server that accepts clients and dispatches them to a proxy handler.
/// Implementations should stop and release resources on Dispose.
/// </summary>
public interface ILoadBalancerServer : IDisposable
{
    /// <summary>
    /// Starts accepting client connections.
    /// </summary>
    void Start();
}
