using LoadBalancer.Core.Models;
using LoadBalancer.Core.Interfaces;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using LoadBalancer.App.Extensions;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace LoadBalancer.App.Admin;

/// <summary>
/// Lightweight admin API hosted inside the same process to manage backend pool at runtime.
/// Endpoints:
///   GET  /backends                        -> list backends with state
///   POST /backends/{address}/remove       -> mark backend as Draining (no new conns); after last conn it becomes Removed
///   POST /backends/{address}/add          -> re-add/undrain a backend (let health checks set Up/Down)
/// If AdminApiKey is set, require header X-Api-Key with matching value.
/// </summary>
public class AdminApiHostedService : IHostedService
{
    private readonly IBackendAdmin _admin;
    private readonly IOptions<LoadBalancerConfig> _config;
    private IHost? _webHost;

    public AdminApiHostedService(IBackendAdmin admin, IOptions<LoadBalancerConfig> config)
    {
        _admin = admin;
        _config = config;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        if (!_config.Value.AdminEnabled) return Task.CompletedTask;

        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            ApplicationName = typeof(AdminApiHostedService).Assembly.GetName().Name ?? "AdminApi",
            Args = Array.Empty<string>(),
        });

        // Configure Kestrel endpoints and TLS if requested
        builder.ConfigureAdminKestrel(_config.Value);

        var app = builder.Build();

        app.UseAdminAuth(_config.Value);

        var basePath = _config.Value.AdminBasePath?.TrimEnd('/') ?? string.Empty;

        app.MapAdminApi(_admin, _config.Value);

        _webHost = app;
        return app.StartAsync(cancellationToken);
    }

    public Task StopAsync(CancellationToken cancellationToken)
    {
        return _webHost?.StopAsync(cancellationToken) ?? Task.CompletedTask;
    }
}
