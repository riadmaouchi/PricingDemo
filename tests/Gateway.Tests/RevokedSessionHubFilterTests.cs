using System.Security.Claims;
using Gateway.Authentication;
using Gateway.OptionChainStreaming;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Gateway.Tests;

public sealed class RevokedSessionHubFilterTests
{
    private readonly IRevokedDeskSessions revokedSessions = Substitute.For<IRevokedDeskSessions>();
    private readonly HubCallerContext caller = Substitute.For<HubCallerContext>();
    private readonly IServiceProvider services = new ServiceCollection().BuildServiceProvider();
    private readonly Hub hub = Substitute.For<Hub>();

    private RevokedSessionHubFilter FilterFor(params Claim[] claims)
    {
        caller.User.Returns(new ClaimsPrincipal(new ClaimsIdentity(claims, "cookie")));
        revokedSessions.IsRevokedAsync("ada", Arg.Any<CancellationToken>()).Returns(true);
        return new RevokedSessionHubFilter(revokedSessions);
    }

    private HubInvocationContext Invocation() => new(caller, services, hub, typeof(OptionChainHub).GetMethod(nameof(OptionChainHub.DescribeVenues))!, []);

    [Fact]
    public async Task A_revoked_user_is_disconnected_at_the_next_call_which_never_runs()
    {
        var filter = FilterFor(new Claim("sub", "ada"));
        var ran = false;

        var refusal = await Should.ThrowAsync<HubException>(async () => await filter.InvokeMethodAsync(Invocation(), _ => { ran = true; return ValueTask.FromResult<object?>(null); }));

        refusal.Message.ShouldBe(RevokedSessionHubFilter.RevokedSession);
        ran.ShouldBeFalse();
        caller.Received(1).Abort();
    }

    [Fact]
    public async Task A_revoked_user_cannot_open_a_new_connection()
    {
        var filter = FilterFor(new Claim("sub", "ada"));
        var opened = false;

        await Should.ThrowAsync<HubException>(() => filter.OnConnectedAsync(new HubLifetimeContext(caller, services, hub), _ => { opened = true; return Task.CompletedTask; }));

        opened.ShouldBeFalse();
        caller.Received(1).Abort();
    }

    [Fact]
    public async Task Every_other_user_connects_and_calls_as_usual()
    {
        var filter = FilterFor(new Claim("sub", "grace"));
        var opened = false;

        await filter.OnConnectedAsync(new HubLifetimeContext(caller, services, hub), _ => { opened = true; return Task.CompletedTask; });
        var answer = await filter.InvokeMethodAsync(Invocation(), _ => ValueTask.FromResult<object?>("venues"));

        opened.ShouldBeTrue();
        answer.ShouldBe("venues");
        caller.DidNotReceive().Abort();
    }
}
