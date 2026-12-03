using System.Net;
using System.Security.Claims;
using Gateway.RequestLimits;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.SignalR;
using NSubstitute;

namespace Gateway.Tests;

public sealed class DeskRequestLimitsTests
{
    private static readonly DeskRequestLimitsOptions SmallLimits = new() { RequestsPerSecond = 1, RequestBurst = 3, HubInvocationsPerSecond = 1, HubInvocationBurst = 2 };

    private static DefaultHttpContext RequestFrom(string? trader, string path = "/api/positions/", string address = "10.0.0.7")
    {
        var context = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity(trader is null ? [] : [new Claim("sub", trader)], "cookie")) };
        context.Request.Path = path;
        context.Connection.RemoteIpAddress = IPAddress.Parse(address);
        return context;
    }

    [Fact]
    public void Requests_are_counted_per_trader_per_address_without_a_session_and_never_on_health_probes()
    {
        DeskRequestLimits.PartitionKeyOf(RequestFrom("trader-1")).ShouldBe("trader:trader-1");
        DeskRequestLimits.PartitionKeyOf(RequestFrom(null)).ShouldBe("address:10.0.0.7");
        DeskRequestLimits.PartitionKeyOf(RequestFrom("trader-1", "/alive")).ShouldBe(DeskRequestLimits.ExemptKey);
        DeskRequestLimits.PartitionKeyOf(RequestFrom(null, "/health")).ShouldBe(DeskRequestLimits.ExemptKey);
    }

    [Fact]
    public void A_trader_beyond_the_burst_is_refused_while_another_trader_still_gets_through()
    {
        using var limiter = DeskRequestLimits.RequestLimiter(SmallLimits);

        var granted = Enumerable.Range(0, 4).Select(_ => limiter.AttemptAcquire(RequestFrom("trader-1")).IsAcquired).ToArray();

        granted.ShouldBe([true, true, true, false]);
        limiter.AttemptAcquire(RequestFrom("trader-2")).IsAcquired.ShouldBeTrue();
        Enumerable.Range(0, 10).All(_ => limiter.AttemptAcquire(RequestFrom("trader-1", "/alive")).IsAcquired).ShouldBeTrue();
    }

    [Fact]
    public async Task A_hub_invocation_beyond_the_budget_of_the_trader_is_refused_without_reaching_the_hub()
    {
        using var limiter = DeskRequestLimits.HubInvocationLimiter(SmallLimits);
        var filter = new HubInvocationLimitFilter(limiter);
        var caller = Substitute.For<HubCallerContext>();
        caller.User.Returns(new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "trader-1")], "cookie")));
        var invocation = new HubInvocationContext(caller, Substitute.For<IServiceProvider>(), Substitute.For<Microsoft.AspNetCore.SignalR.Hub>(), typeof(Microsoft.AspNetCore.SignalR.Hub).GetMethod(nameof(Microsoft.AspNetCore.SignalR.Hub.Dispose))!, []);
        var reachedTheHub = 0;
        ValueTask<object?> ReachTheHub(HubInvocationContext _)
        {
            reachedTheHub++;
            return ValueTask.FromResult<object?>(null);
        }

        await filter.InvokeMethodAsync(invocation, ReachTheHub);
        await filter.InvokeMethodAsync(invocation, ReachTheHub);
        await Should.ThrowAsync<HubException>(() => filter.InvokeMethodAsync(invocation, ReachTheHub).AsTask());

        reachedTheHub.ShouldBe(2);
    }
}
