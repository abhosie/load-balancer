using System.Net.Sockets;

namespace LoadBalancer.Core.Interfaces;

/// <summary>
/// Proxies a client TCP connection to a selected backend, handling bidirectional I/O and timeouts.
/// </summary>
public interface IProxyHandler
{
    /// <summary>
    /// Handle a single accepted client by connecting to a chosen backend and piping data.
    /// </summary>
    Task HandleClientAsync(TcpClient client, CancellationToken cancellationToken = default);
}
