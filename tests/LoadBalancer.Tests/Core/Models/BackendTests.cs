using System;
using LoadBalancer.Core.Models;

namespace LoadBalancer.Tests.Core.Models;

public class BackendTests
{
    [Fact]
    public void MarkUp_And_MarkDown_Toggle_State()
    {
        var b = new Backend("a:1");
        b.MarkDown();
        Assert.Equal(BackendState.Down, b.State);
        b.MarkUp();
        Assert.Equal(BackendState.Up, b.State);
    }

    [Fact]
    public void StartDrain_Removes_When_No_Active()
    {
        var b = new Backend("a:1");
        b.StartDrain();
        Assert.Equal(BackendState.Removed, b.State);
    }

    [Fact]
    public void Draining_Transitions_To_Removed_On_Last_Disconnect()
    {
        var b = new Backend("a:1");
        b.IncrementActive();
        b.IncrementActive();
        b.StartDrain();
        Assert.Equal(BackendState.Draining, b.State);
        b.DecrementActive();
        Assert.Equal(BackendState.Draining, b.State);
        b.DecrementActive();
        Assert.Equal(BackendState.Removed, b.State);
    }

    [Fact]
    public void TouchCheck_Sets_LastCheck()
    {
        var b = new Backend("a:1");
        var t = new DateTime(2020,1,1,0,0,0, DateTimeKind.Utc);
        b.TouchCheck(t);
        Assert.Equal(t, b.LastCheck);
    }

    [Fact]
    public void Parse_Splits_Host_And_Port()
    {
        var b = new Backend("host.example:1234");
        var (h, p) = b.Parse();
        Assert.Equal("host.example", h);
        Assert.Equal(1234, p);
    }
}
