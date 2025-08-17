using System.Net.Sockets;
using LoadBalancer.Core.Interfaces;
using Microsoft.Extensions.Logging;

namespace LoadBalancer.Core.Services;

/// <summary>
/// Handles bidirectional TCP proxying between a client and a selected backend.
/// Selection and state are delegated to the backend pool; this class only moves bytes
/// and updates the active-connection counters.
/// </summary>
public class ProxyHandler : IProxyHandler
{
    private readonly IBackendProxy _backendPool;
    private readonly TimeSpan _connectTimeout;
    private readonly TimeSpan _ioTimeout;
    private readonly ILogger<ProxyHandler>? _logger;

    public ProxyHandler(IBackendProxy backendPool, TimeSpan? connectTimeout = null, TimeSpan? ioTimeout = null, ILogger<ProxyHandler>? logger = null)
    {
        _backendPool = backendPool;
        _connectTimeout = connectTimeout ?? TimeSpan.FromSeconds(5);
        _ioTimeout = ioTimeout ?? TimeSpan.FromSeconds(30);
        _logger = logger;
    }

    /// <summary>
    /// Proxy a single client connection to a selected backend.
    /// </summary>
    public async Task HandleClientAsync(TcpClient client, CancellationToken cancellationToken = default)
    {
        // Pick the next eligible backend (Up state only). Returns null if none available.
    var endpoint = _backendPool.GetNextBackend();
    if (endpoint == null)
        {
            _logger?.LogWarning("No available backends; closing client connection");
            client.Close();
            return;
        }

        try
        {
            using var backendClient = new TcpClient();
            var (host, port) = (endpoint.Value.Host, endpoint.Value.Port);

            // Try connecting to the selected backend with a timeout
            var connectTask = backendClient.ConnectAsync(host, port);
            var completed = await Task.WhenAny(connectTask, Task.Delay(_connectTimeout, cancellationToken));
            if (completed != connectTask)
                throw new TimeoutException($"Connecting to backend {endpoint.Value.Address} timed out");

            // Count this connection towards the backend before data starts flowing
            _backendPool.NotifyConnectionStart(endpoint.Value.Address);

            using var clientStream = client.GetStream();
            using var backendStream = backendClient.GetStream();

            // Note: These socket timeouts (SO_RCVTIMEO/SO_SNDTIMEO) apply to blocking sync I/O only.
            // Our proxy uses async reads/writes below, which DO NOT honor these values.
            // We keep them set as a defense-in-depth in case future changes introduce any sync ops.
            client.ReceiveTimeout = (int)_ioTimeout.TotalMilliseconds;
            client.SendTimeout = (int)_ioTimeout.TotalMilliseconds;
            backendClient.ReceiveTimeout = (int)_ioTimeout.TotalMilliseconds;
            backendClient.SendTimeout = (int)_ioTimeout.TotalMilliseconds;

            // Start bidirectional copy with per-read/write async timeouts; stop when either completes.
            // Async Stream.ReadAsync/WriteAsync don't respect socket timeouts, so we enforce timeouts
            // explicitly via CancellationTokenSource.CancelAfter around each operation.
            using var linkCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var t1 = PumpAsync(clientStream, backendStream, _ioTimeout, linkCts.Token);
            var t2 = PumpAsync(backendStream, clientStream, _ioTimeout, linkCts.Token);
            await Task.WhenAny(t1, t2);
            // Signal the other pump to stop promptly (disposal alone doesn't cancel awaits)
            linkCts.Cancel();
        }
        catch (Exception ex)
        {
            if (endpoint is not null)
            {
                _logger?.LogError(ex, "Proxy failure for backend {backend}", endpoint.Value.Address);
            }
        }
        finally
        {
            if (endpoint is not null)
            {
                _backendPool.NotifyConnectionEnd(endpoint.Value.Address);
            }
            client.Close();
        }
    }

    /// <summary>
    /// Copies bytes from source to dest using async I/O with an explicit timeout per read and per write.
    /// Rationale:
    /// - Socket ReceiveTimeout/SendTimeout affect only blocking sync calls, not async ReadAsync/WriteAsync.
    /// - To prevent stalls, we wrap each async I/O in a linked CTS with CancelAfter(ioTimeout).
    /// - When one direction completes (EOF or error/timeout), the caller cancels the sibling pump and exits.
    /// </summary>
    private static async Task PumpAsync(NetworkStream source, NetworkStream dest, TimeSpan ioTimeout, CancellationToken ct)
    {
        var buffer = new byte[81920];
        while (true)
        {
            // Read with timeout via CancelAfter on a linked CTS
            using (var readCts = CancellationTokenSource.CreateLinkedTokenSource(ct))
            {
                readCts.CancelAfter(ioTimeout);
                var read = await source.ReadAsync(buffer.AsMemory(0, buffer.Length), readCts.Token).ConfigureAwait(false);
                if (read == 0) break;

                // Write with timeout via CancelAfter on a linked CTS
                using var writeCts = CancellationTokenSource.CreateLinkedTokenSource(ct);
                writeCts.CancelAfter(ioTimeout);
                await dest.WriteAsync(buffer.AsMemory(0, read), writeCts.Token).ConfigureAwait(false);
            }
        }
    }
}
