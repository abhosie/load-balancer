using System.Net;
using System.Net.Sockets;
using LoadBalancer.Core.Interfaces;

namespace LoadBalancer.Core.Services;

/// <summary>
/// Accepts client TCP connections and dispatches each to <see cref="IProxyHandler"/>.
/// Designed for graceful shutdown: Dispose cancels the accept loop and stops the listener.
/// </summary>
public class TcpLoadBalancer : ILoadBalancerServer
{
    private readonly TcpListener _listener;
    private readonly IProxyHandler _proxy;
    private readonly CancellationTokenSource _cts = new();
    private Task? _acceptLoop;
    private bool _disposed;

    public TcpLoadBalancer(IPAddress listenAddress, int port, IProxyHandler proxy)
    {
        _listener = new TcpListener(listenAddress, port);
        _proxy = proxy;
    }

    /// <summary>
    /// Starts the TCP listener and begins accepting client connections in the background.
    /// Each accepted client is proxied independently via <see cref="IProxyHandler"/>.
    /// </summary>
    public void Start()
    {
        _listener.Start();
        // Run accept loop in background; each client is handled independently
        _acceptLoop = Task.Run(AcceptLoopAsync);
    }

    /// <summary>
    /// The actual bound IP/port of the listener.
    /// Useful when binding to port 0 (ephemeral) and for diagnostics.
    /// Valid after <see cref="Start"/> has been called.
    /// </summary>
    public IPEndPoint LocalEndpoint => (IPEndPoint)_listener.LocalEndpoint;

    /// <summary>
    /// Background accept loop. Runs until cancellation via <see cref="_cts"/>.
    /// For each accepted client, schedules proxy handling on the thread pool.
    /// </summary>
    private async Task AcceptLoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            TcpClient? client = null;
            try
            {
                // Accept blocks until a client connects or cancellation is requested.
                client = await _listener.AcceptTcpClientAsync(_cts.Token);

                // Hand off the client to the proxy. Fire-and-forget is fine here because
                // each connection is independent; the accept loop should continue quickly.
                _ = Task.Run(() => _proxy.HandleClientAsync(client, _cts.Token));
            }
            catch (OperationCanceledException)
            {
                // Cancellation requested (shutdown). Close any partially accepted client and exit.
                client?.Close();
                break;
            }
            catch (ObjectDisposedException)
            {
                // Listener disposed while awaiting accept. Close client (if any) and exit gracefully.
                client?.Close();
                break;
            }
            catch
            {
                // Unexpected accept error. Close the client and continue the loop to remain available.
                client?.Close();
            }
        }
    }

    /// <summary>
    /// Stop accepting and release resources. Safe to call multiple times.
    /// </summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
    // Signal the accept loop and in-flight proxies to stop.
    try { _cts.Cancel(); } catch (ObjectDisposedException) { }
    // Stop the listener socket (unblock Accept).
    try { _listener.Stop(); } catch { }
    // Give the accept loop a brief chance to exit.
    try { _acceptLoop?.Wait(TimeSpan.FromSeconds(1)); } catch { }
    // Release the CTS resources.
    try { _cts.Dispose(); } catch { }
    }
}
