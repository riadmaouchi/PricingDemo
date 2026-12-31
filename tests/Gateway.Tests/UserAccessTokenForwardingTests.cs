using System.Security.Claims;
using Gateway.Authentication;
using Gateway.ReverseProxy;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Yarp.ReverseProxy.Configuration;
using Yarp.ReverseProxy.Transforms;
using Yarp.ReverseProxy.Transforms.Builder;

namespace Gateway.Tests;

public sealed class UserAccessTokenForwardingTests
{
    private readonly IAuthenticationService authentication = Substitute.For<IAuthenticationService>();

    private DefaultHttpContext SignedInRequest()
    {
        var services = new ServiceCollection().AddSingleton(authentication).AddSingleton<Microsoft.Extensions.Logging.ILoggerFactory>(NullLoggerFactory.Instance).BuildServiceProvider();
        return new DefaultHttpContext
        {
            RequestServices = services,
            User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "trader-1")], "cookie")),
        };
    }

    [Fact]
    public async Task A_renewed_access_token_lets_the_request_reach_the_api()
    {
        var context = SignedInRequest();
        var reachedTheApi = false;

        await UserAccessTokenForwarding.EndSessionWithoutUserAccessTokenAsync(context, () => { reachedTheApi = true; return Task.CompletedTask; }, _ => Task.FromResult<string?>("access-token"));

        reachedTheApi.ShouldBeTrue();
        context.Response.StatusCode.ShouldBe(StatusCodes.Status200OK);
        await authentication.DidNotReceiveWithAnyArgs().SignOutAsync(default!, default, default);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task A_session_whose_access_token_can_no_longer_be_renewed_is_closed_instead_of_calling_the_api_anonymously(string? renewedToken)
    {
        var context = SignedInRequest();
        var reachedTheApi = false;

        await UserAccessTokenForwarding.EndSessionWithoutUserAccessTokenAsync(context, () => { reachedTheApi = true; return Task.CompletedTask; }, _ => Task.FromResult(renewedToken));

        reachedTheApi.ShouldBeFalse();
        context.Response.StatusCode.ShouldBe(StatusCodes.Status401Unauthorized);
        context.Response.ContentType.ShouldBe(RefusedCalls.MediaType);
        await authentication.Received(1).SignOutAsync(context, CookieAuthenticationDefaults.AuthenticationScheme, Arg.Any<AuthenticationProperties?>());
    }

    [Theory]
    [InlineData("access-token", "Bearer access-token")]
    [InlineData(null, null)]
    public async Task An_api_receives_the_access_token_of_the_user_and_never_the_cookie_of_the_session(string? accessToken, string? authorization)
    {
        var context = SignedInRequest();
        using var forwarded = new HttpRequestMessage(HttpMethod.Get, "https://positions.test/positions");
        forwarded.Headers.Add("Cookie", "__Host-pricing-session=secret");
        var transforms = new TransformBuilderContext { Services = context.RequestServices, Route = new RouteConfig(), Cluster = new ClusterConfig() };
        UserAccessTokenForwarding.ForwardUserAccessToken(transforms);

        await UserAccessTokenForwarding.EndSessionWithoutUserAccessTokenAsync(context, () => Task.CompletedTask, _ => Task.FromResult(accessToken));
        await transforms.RequestTransforms.ShouldHaveSingleItem().ApplyAsync(new RequestTransformContext { HttpContext = context, ProxyRequest = forwarded });

        forwarded.Headers.Contains("Cookie").ShouldBeFalse();
        forwarded.Headers.Authorization?.ToString().ShouldBe(authorization);
        (forwarded.Headers.Authorization is null).ShouldBe(authorization is null);
    }
}
