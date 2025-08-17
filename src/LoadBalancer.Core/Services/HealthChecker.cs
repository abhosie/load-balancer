using System.Net.Sockets;
using LoadBalancer.Core.Interfaces;

namespace LoadBalancer.Core.Services;

/// <summary>
/// Periodically checks backend TCP reachability to update Up/Down states.
/// Draining stays Draining (kept out of selection) and Removed remains untouched.
/// </summary>
public class HealthChecker : IHealthChecker
{
    private readonly IBackendHealthCheck _backendPool;
    private readonly TimeSpan _interval;
    private readonly CancellationTokenSource _cts = new();
    private Task? _loop;
    private bool _disposed;

    public HealthChecker(IBackendHealthCheck backendPool, TimeSpan? interval = null)
    {
        _backendPool = backendPool;
        _interval = interval ?? TimeSpan.FromSeconds(5);
    }

    /// <summary>
    /// Starts the periodic background probing loop.
    /// </summary>
    public void Start() => _loop = Task.Run(RunAsync);

    /// <summary>
    /// Background loop: iterate all backends, probe, then delay until next interval.
    /// </summary>
    private async Task RunAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            var backends = _backendPool.Backends;
            foreach (var backend in backends)
            {
                var addr = backend.Address;
                var host = backend.Endpoint.Host;
                var port = backend.Endpoint.Port;
                try
                {
                    using var client = new TcpClient();
                    var connectTask = client.ConnectAsync(host, port);
                    var timeoutTask = Task.Delay(TimeSpan.FromSeconds(2), _cts.Token);
                    var completed = await Task.WhenAny(connectTask, timeoutTask);
                    if (completed != connectTask)
                    {
                        if (backend.State != Models.BackendState.Removed)
                            _backendPool.MarkDown(addr);
                    }
                    else
                    {
                        await connectTask;
                        if (backend.State is not (Models.BackendState.Draining or Models.BackendState.Removed))
                            _backendPool.MarkUp(addr);
                    }
                }
                catch
                {
                    if (backend.State != Models.BackendState.Removed)
                        _backendPool.MarkDown(addr);
                }
                finally
                {
                    _backendPool.Touch(addr);
                }
            }

            try { await Task.Delay(_interval, _cts.Token); }
            catch (TaskCanceledException) { }
        }
    }

    /// <summary>
    /// Stop the loop and cleanup; safe to call multiple times.
    /// </summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _cts.Cancel(); } catch (ObjectDisposedException) { }
        try { _loop?.Wait(TimeSpan.FromSeconds(1)); } catch { }
        try { _cts.Dispose(); } catch { }
    }
}
