using System.Net;
using System.Net.Sockets;
using LoadBalancer.Core.Services;
using LoadBalancer.Core.Interfaces;

namespace LoadBalancer.Tests.Core.Services;

public class ProxyHandlerIntegrationTests
{
    private static TcpListener StartEchoServer()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        _ = Task.Run(async () =>
        {
            while (true)
            {
                TcpClient? c = null;
                try
                {
                    c = await l.AcceptTcpClientAsync();
                    _ = Task.Run(async () =>
                    {
                        using var s = c.GetStream();
                        var buf = new byte[8192];
                        int n;
                        while ((n = await s.ReadAsync(buf, 0, buf.Length)) > 0)
                        {
                            await s.WriteAsync(buf, 0, n);
                        }
                    });
                }
                catch { c?.Close(); break; }
            }
        });
        return l;
    }

    [Fact(Timeout = 10000)]
    public async Task EndToEnd_Echo_Through_LoadBalancer()
    {
        var backend = StartEchoServer();
        var port = ((IPEndPoint)backend.LocalEndpoint).Port;

        var pool = new BackendPool(new[] { $"127.0.0.1:{port}" });
        using var hc = new HealthChecker(pool, TimeSpan.FromMilliseconds(200));
        hc.Start();
        var proxy = new ProxyHandler(pool, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(5));
        using var lb = new TcpLoadBalancer(IPAddress.Loopback, 0, proxy);
        lb.Start();

        var listenPort = lb.LocalEndpoint.Port;

        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, listenPort);
        using var stream = client.GetStream();
        var data = System.Text.Encoding.UTF8.GetBytes("hello");
        await stream.WriteAsync(data);
        var buf = new byte[5];
        var read = 0;
        while (read < 5)
        {
            var n = await stream.ReadAsync(buf, read, buf.Length - read);
            if (n == 0) break;
            read += n;
        }
        var s = System.Text.Encoding.UTF8.GetString(buf);
        Assert.Equal("hello", s);

        backend.Stop();
    }

    [Fact(Timeout = 10000)]
    public async Task Draining_Flips_To_Removed_When_Last_Connection_Closes()
    {
        var backend = StartEchoServer();
        var port = ((IPEndPoint)backend.LocalEndpoint).Port;

        var pool = new BackendPool(new[] { $"127.0.0.1:{port}" });
        using var hc = new HealthChecker(pool, TimeSpan.FromMilliseconds(200));
        hc.Start();
        var proxy = new ProxyHandler(pool, TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(5));
        using var lb = new TcpLoadBalancer(IPAddress.Loopback, 0, proxy);
        lb.Start();
        var listenPort = lb.LocalEndpoint.Port;

        using var client = new TcpClient();
        await client.ConnectAsync(IPAddress.Loopback, listenPort);
        var beAddr = $"127.0.0.1:{port}";
        pool.RemoveFromRotation(beAddr);

        client.Close();
        await Task.Delay(300); // allow finally to run

        var state = pool.Backends.First(b => b.Address == beAddr).State;
        Assert.Equal(LoadBalancer.Core.Models.BackendState.Removed, state);

        backend.Stop();
    }
}
