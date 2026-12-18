using System.Net;
using System.Security.Claims;
using System.Threading.RateLimiting;
using Gateway.RequestLimits;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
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
        var invocation = new HubInvocationContext(caller, Substitute.For<IServiceProvider>(), Substitute.For<Hub>(), typeof(Hub).GetMethod(nameof(Hub.Dispose))!, []);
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

    [Fact]
    public void A_request_without_a_session_nor_an_address_is_counted_as_unknown_and_hub_messages_are_capped_at_32_kilobytes()
    {
        var context = RequestFrom(null);
        context.Connection.RemoteIpAddress = null;

        DeskRequestLimits.PartitionKeyOf(context).ShouldBe("address:unknown");
        new DeskRequestLimitsOptions().MaximumHubMessageBytes.ShouldBe(32 * 1024);
    }

    [Fact]
    public void The_gateway_reads_its_limits_from_configuration_and_applies_them_to_requests_and_hubs()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Configuration["Gateway:RequestLimits:RequestBurst"] = "7";
        builder.Configuration["Gateway:RequestLimits:MaximumHubMessageBytes"] = "4096";

        builder.AddDeskRequestLimits();
        using var services = builder.Services.BuildServiceProvider();

        services.GetRequiredService<DeskRequestLimitsOptions>().RequestBurst.ShouldBe(7);
        services.GetRequiredService<PartitionedRateLimiter<string>>().ShouldNotBeNull();
        var rateLimiting = services.GetRequiredService<IOptions<RateLimiterOptions>>().Value;
        rateLimiting.RejectionStatusCode.ShouldBe(StatusCodes.Status429TooManyRequests);
        rateLimiting.GlobalLimiter.ShouldNotBeNull();
        var hubs = services.GetRequiredService<IOptions<HubOptions>>().Value;
        (hubs.MaximumReceiveMessageSize, hubs.MaximumParallelInvocationsPerClient).ShouldBe((4096, 1));
    }

    [Fact]
    public async Task A_refused_request_tells_when_to_come_back()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.AddDeskRequestLimits();
        using var services = builder.Services.BuildServiceProvider();
        var rateLimiting = services.GetRequiredService<IOptions<RateLimiterOptions>>().Value;
        using var limiter = DeskRequestLimits.RequestLimiter(SmallLimits);
        var context = RequestFrom("trader-1");
        RateLimitLease refused = null!;
        for (var attempt = 0; attempt < 4; attempt++)
        {
            refused = limiter.AttemptAcquire(context);
        }

        await rateLimiting.OnRejected!(new OnRejectedContext { HttpContext = context, Lease = refused }, TestContext.Current.CancellationToken);

        refused.IsAcquired.ShouldBeFalse();
        context.Response.Headers.RetryAfter.ToString().ShouldBe("1");
    }

    [Fact]
    public async Task Hub_invocations_are_counted_per_trader_and_per_connection_without_a_session()
    {
        using var limiter = DeskRequestLimits.HubInvocationLimiter(SmallLimits);
        var filter = new HubInvocationLimitFilter(limiter);
        static HubInvocationContext InvocationOf(string? trader, string connectionId)
        {
            var caller = Substitute.For<HubCallerContext>();
            caller.User.Returns(trader is null ? null : new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", trader)], "cookie")));
            caller.ConnectionId.Returns(connectionId);
            return new HubInvocationContext(caller, Substitute.For<IServiceProvider>(), Substitute.For<Hub>(), typeof(Hub).GetMethod(nameof(Hub.Dispose))!, []);
        }
        static ValueTask<object?> ReachTheHub(HubInvocationContext _) => ValueTask.FromResult<object?>(null);

        foreach (var invocation in new[] { InvocationOf("trader-1", "a"), InvocationOf("trader-1", "b") })
        {
            await filter.InvokeMethodAsync(invocation, ReachTheHub);
        }
        var refusal = await Should.ThrowAsync<HubException>(() => filter.InvokeMethodAsync(InvocationOf("trader-1", "c"), ReachTheHub).AsTask());

        refusal.Message.ShouldContain("slow down");
        await filter.InvokeMethodAsync(InvocationOf("trader-2", "d"), ReachTheHub);
        await filter.InvokeMethodAsync(InvocationOf(null, "e"), ReachTheHub);
        await filter.InvokeMethodAsync(InvocationOf(null, "e"), ReachTheHub);
        await filter.InvokeMethodAsync(InvocationOf(null, "f"), ReachTheHub);
    }
}
