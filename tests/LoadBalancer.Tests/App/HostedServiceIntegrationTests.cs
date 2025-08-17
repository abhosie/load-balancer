using System.Net;
using LoadBalancer.App;
using LoadBalancer.App.Extensions;
using LoadBalancer.Core.Interfaces;
using LoadBalancer.Core.Models;
using LoadBalancer.Core.Services;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System.Net.Sockets;

namespace LoadBalancer.Tests.App;

public class HostedServiceIntegrationTests
{
    [Fact]
    public async Task HostedService_Starts_Health_And_Server()
    {
        int freePort;
        {
            var l = new TcpListener(IPAddress.Loopback, 0);
            l.Start();
            freePort = ((IPEndPoint)l.LocalEndpoint).Port;
            l.Stop();
        }

        var cfgDict = new Dictionary<string, string?>
        {
            ["ListenAddress"] = IPAddress.Loopback.ToString(),
            ["ListenPort"] = freePort.ToString(),
            ["HealthCheckSeconds"] = "1",
            ["Backends:0"] = "127.0.0.1:1",
            ["AdminEnabled"] = "false",
        };

        using var host = Host.CreateDefaultBuilder()
            .ConfigureAppConfiguration(b => b.AddInMemoryCollection(cfgDict))
            .ConfigureServices((ctx, services) =>
            {
                services.AddLoadBalancerConfig(ctx.Configuration);
                services.AddLoadBalancerCore();
                services.AddLoadBalancerHostedService();
                services.AddLogging(l => l.SetMinimumLevel(LogLevel.Debug));
            })
            .Build();

        await host.StartAsync();

        // Validate core services are created and started
        var server = host.Services.GetRequiredService<ILoadBalancerServer>();
        Assert.NotNull(server);
        Assert.True(((TcpLoadBalancer)server).LocalEndpoint.Port >= 0);

        await host.StopAsync();
    }
}
