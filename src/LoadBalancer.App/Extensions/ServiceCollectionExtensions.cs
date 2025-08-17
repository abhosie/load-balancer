using System.Net;
using LoadBalancer.Core.Models;
using LoadBalancer.Core.Interfaces;
using LoadBalancer.Core.Services;
using LoadBalancer.App.Admin;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace LoadBalancer.App.Extensions;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Bind configuration into LoadBalancerConfig.
    /// </summary>
    public static IServiceCollection AddLoadBalancerConfig(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<LoadBalancerConfig>().Bind(configuration).Validate(cfg => cfg is not null, "Configuration is null");
        services.AddSingleton<IValidateOptions<LoadBalancerConfig>, LoadBalancerConfigValidator>();
        return services;
    }

    /// <summary>
    /// Register the core services (pool, proxy, health checker, TCP server).
    /// </summary>
    public static IServiceCollection AddLoadBalancerCore(this IServiceCollection services)
    {
        services.AddSingleton(sp =>
        {
            var monitor = sp.GetRequiredService<IOptionsMonitor<LoadBalancerConfig>>();
            var pool = new BackendPool(monitor.CurrentValue.Backends);
            return pool;
        });
        services.AddSingleton<IBackendProxy>(sp => sp.GetRequiredService<BackendPool>());
        services.AddSingleton<IBackendAdmin>(sp => sp.GetRequiredService<BackendPool>());
        services.AddSingleton<IBackendHealthCheck>(sp => sp.GetRequiredService<BackendPool>());
        services.AddSingleton<IProxyHandler, ProxyHandler>();
        services.AddSingleton<IHealthChecker>(sp =>
        {
            var opts = sp.GetRequiredService<IOptionsMonitor<LoadBalancerConfig>>().CurrentValue;
            return new HealthChecker(sp.GetRequiredService<IBackendHealthCheck>(), TimeSpan.FromSeconds(opts.HealthCheckSeconds));
        });
        services.AddSingleton<ILoadBalancerServer>(sp =>
        {
            var opts = sp.GetRequiredService<IOptionsMonitor<LoadBalancerConfig>>().CurrentValue;
            var ip = IPAddress.Parse(opts.ListenAddress);
            return new TcpLoadBalancer(ip, opts.ListenPort, sp.GetRequiredService<IProxyHandler>());
        });
        return services;
    }

    /// <summary>
    /// Register hosted services: the main load balancer and the optional admin API.
    /// </summary>
    public static IServiceCollection AddLoadBalancerHostedService(this IServiceCollection services)
    {
        services.AddHostedService<LoadBalancerHostedService>();
        // Admin API is added but will noop if disabled via config
        services.AddHostedService<AdminApiHostedService>();
        return services;
    }
}
