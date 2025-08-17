using LoadBalancer.Core.Interfaces;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using LoadBalancer.Core.Models;

namespace LoadBalancer.App;

/// <summary>
/// Hosted service that starts health checks and the TCP server, and logs startup info.
/// </summary>
public class LoadBalancerHostedService : IHostedService
{
    private readonly IHealthChecker _healthChecker;
    private readonly ILoadBalancerServer _server;
    private readonly ILogger<LoadBalancerHostedService> _logger;
    private readonly IOptions<LoadBalancerConfig> _config;

    public LoadBalancerHostedService(
        IHealthChecker healthChecker,
        ILoadBalancerServer server,
        ILogger<LoadBalancerHostedService> logger,
        IOptions<LoadBalancerConfig> config)
    {
        _healthChecker = healthChecker;
        _server = server;
        _logger = logger;
        _config = config;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        var cfg = _config.Value;
        _logger.LogInformation("Starting TCP Load Balancer on {addr}:{port}", cfg.ListenAddress, cfg.ListenPort);
        _logger.LogInformation("Backends: {backends}", string.Join(", ", cfg.Backends));

        _healthChecker.Start();
        _server.Start();
        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        if (_server is IDisposable d1) d1.Dispose();
        if (_healthChecker is IDisposable d2) d2.Dispose();
        _logger.LogInformation("Load balancer stopped");
        return Task.CompletedTask;
    }
}
