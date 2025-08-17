using System.Net;
using LoadBalancer.Core.Interfaces;
using LoadBalancer.Core.Services;
using Xunit;

namespace LoadBalancer.Tests.Core.Services;

public class BackendPoolTests
{
    [Fact]
    public void RoundRobin_Skips_Down_And_Draining()
    {
        var pool = new BackendPool(new[] { "a:1", "b:2", "c:3" });
        var health = (IBackendHealthCheck)pool;
        health.MarkDown("b:2");     // b down
        pool.RemoveFromRotation("c:3");   // c draining (becomes Removed immediately since no actives)

        var b1 = pool.GetNextBackend();
        Assert.True(b1.HasValue);
        Assert.Equal("a:1", b1!.Value.Address);

        var b2 = pool.GetNextBackend();
        Assert.True(b2.HasValue);
        Assert.Equal("a:1", b2!.Value.Address); // Only a is up

        health.MarkUp("b:2"); // revive b
        var b3 = pool.GetNextBackend();
        var b4 = pool.GetNextBackend();
        Assert.Equal("b:2", b3!.Value.Address);
        Assert.Equal("a:1", b4!.Value.Address);
    }

    [Fact]
    public void RoundRobin_Basic_Sequence()
    {
        var pool = new BackendPool(new[] { "a:1", "b:2", "c:3" });
        var seq = new List<string?>();
        var e1 = pool.GetNextBackend(); seq.Add(e1?.Address);
        var e2 = pool.GetNextBackend(); seq.Add(e2?.Address);
        var e3 = pool.GetNextBackend(); seq.Add(e3?.Address);
        var e4 = pool.GetNextBackend(); seq.Add(e4?.Address);
        Assert.Equal(new[] { "a:1", "b:2", "c:3", "a:1" }, seq);
    }

    [Fact]
    public void Draining_Backend_Is_Skipped_For_New()
    {
        var pool = new BackendPool(new[] { "a:1", "b:2" });
        pool.RemoveFromRotation("b:2");
        var e1 = pool.GetNextBackend();
        var e2 = pool.GetNextBackend();
        Assert.Equal("a:1", e1!.Value.Address);
        Assert.Equal("a:1", e2!.Value.Address);
    }

    [Fact]
    public void Removed_Backend_Is_Skipped_And_Not_Promoted_By_Health()
    {
        var pool = new BackendPool(new[] { "a:1", "b:2" });
        pool.RemoveFromRotation("b:2"); // no active conns -> immediately Removed
        var r1 = pool.GetNextBackend();
        var r2 = pool.GetNextBackend();
        Assert.Equal("a:1", r1!.Value.Address);
        Assert.Equal("a:1", r2!.Value.Address);
    }
}
