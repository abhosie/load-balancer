using System.Net;
using System.Net.Http.Json;
using System.Net.Sockets;
using LoadBalancer.App.Admin;
using LoadBalancer.App.Extensions;
using LoadBalancer.Core.Interfaces;
using LoadBalancer.Core.Models;
using LoadBalancer.Core.Services;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Options;

namespace LoadBalancer.Tests.App;

public class AdminApiIntegrationTests
{
    private static int GetFreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var p = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return p;
    }

    [Fact]
    public async Task List_And_Readd_Backend_Works()
    {
        var pool = new BackendPool(new[] { "a:1" });
        var port = GetFreePort();
        var cfg = new LoadBalancerConfig
        {
            AdminEnabled = true,
            AdminListenAddress = "127.0.0.1",
            AdminPort = port,
            AdminApiKey = null,
            AdminBasePath = "",
        };
        var svc = new AdminApiHostedService(pool, Options.Create(cfg));
        await svc.StartAsync(CancellationToken.None);

    using var http = new HttpClient { BaseAddress = new Uri($"http://{cfg.AdminListenAddress}:{cfg.AdminPort}") };
        var list = await http.GetFromJsonAsync<List<BackendSnapshot>>("/backends");
        Assert.NotNull(list);
        Assert.Single(list);
        Assert.Equal("a:1", list![0].Address);

        // Remove then re-add via API
    var remove = await http.PostAsync("/backends/a:1/remove", null);
        remove.EnsureSuccessStatusCode();
    var afterRemove = await http.GetFromJsonAsync<List<BackendSnapshot>>("/backends");
    Assert.NotNull(afterRemove);
    Assert.Equal(BackendState.Removed, afterRemove![0].State);
        var add = await http.PostAsync("/backends/a:1/add", null);
        add.EnsureSuccessStatusCode();
    var afterAdd = await http.GetFromJsonAsync<List<BackendSnapshot>>("/backends");
    Assert.NotNull(afterAdd);
    Assert.Equal(BackendState.Down, afterAdd![0].State);

        await svc.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task AdminApi_Requires_ApiKey_When_Configured()
    {
        var adminPort = GetFreePort();

        var host = new HostBuilder()
            .ConfigureServices(s =>
            {
                s.AddLogging();
                s.AddLoadBalancerCore();
                s.AddHostedService<AdminApiHostedService>();
                s.Configure<LoadBalancerConfig>(o =>
                {
                    o.ListenPort = 12345; // not used in this test
                    o.Backends = new List<string> { "127.0.0.1:9" };
                    o.AdminPort = adminPort;
                    o.AdminBasePath = ""; // root
                    o.AdminApiKey = "secret";
                    o.AdminEnabled = true;
                });
            })
            .Build();

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await host.StartAsync(cts.Token);
        try
        {
            using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{adminPort}") };

            // Without key -> 401
            var resp = await http.GetAsync("/backends");
            Assert.Equal(HttpStatusCode.Unauthorized, resp.StatusCode);

            // With correct key -> 200
            http.DefaultRequestHeaders.Add("X-Api-Key", "secret");
            var resp2 = await http.GetAsync("/backends");
            Assert.Equal(HttpStatusCode.OK, resp2.StatusCode);
        }
        finally
        {
            await host.StopAsync(CancellationToken.None);
            host.Dispose();
        }
    }

    [Fact]
    public async Task AdminApi_Respects_AdminBasePath()
    {
        var adminPort = GetFreePort();

        var host = new HostBuilder()
            .ConfigureServices(s =>
            {
                s.AddLogging();
                s.AddLoadBalancerCore();
                s.AddHostedService<AdminApiHostedService>();
                s.Configure<LoadBalancerConfig>(o =>
                {
                    o.ListenPort = 12345; // not used in this test
                    o.Backends = new List<string> { "127.0.0.1:9" };
                    o.AdminPort = adminPort;
                    o.AdminBasePath = "/admin"; // non-root
                    o.AdminEnabled = true;
                });
            })
            .Build();

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        await host.StartAsync(cts.Token);
        try
        {
            using var http = new HttpClient { BaseAddress = new Uri($"http://127.0.0.1:{adminPort}") };

            // Wrong base path -> 404
            var wrong = await http.GetAsync("/backends");
            Assert.Equal(HttpStatusCode.NotFound, wrong.StatusCode);

            // Correct base path -> 200
            var ok = await http.GetAsync("/admin/backends");
            Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        }
        finally
        {
            await host.StopAsync(CancellationToken.None);
            host.Dispose();
        }
    }
}
