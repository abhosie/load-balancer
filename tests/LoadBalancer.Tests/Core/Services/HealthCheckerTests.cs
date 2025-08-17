using System.Net;
using System.Net.Sockets;
using LoadBalancer.Core.Models;
using LoadBalancer.Core.Services;
using LoadBalancer.Core.Interfaces;

namespace LoadBalancer.Tests.Core.Services;

public class HealthCheckerTests
{
    [Fact]
    public async Task HealthChecker_Marks_Up_Down()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        _ = Task.Run(async () =>
        {
            while (true)
            {
                try { var c = await listener.AcceptTcpClientAsync(); c.Close(); } catch { break; }
            }
        });

        // Find a closed port
        int closedPort;
        var tmp = new TcpListener(IPAddress.Loopback, 0);
        tmp.Start();
        closedPort = ((IPEndPoint)tmp.LocalEndpoint).Port;
        tmp.Stop();

        var pool = new BackendPool(new[] { $"127.0.0.1:{port}", $"127.0.0.1:{closedPort}" });
        using var hc = new HealthChecker(pool, TimeSpan.FromMilliseconds(200));
        hc.Start();
        await Task.Delay(800);

        var b1 = pool.Backends[0];
        var b2 = pool.Backends[1];
        Assert.True(b1.State == BackendState.Up || b1.State == BackendState.Draining);
        Assert.Equal(BackendState.Down, b2.State);

        listener.Stop();
    }
}
