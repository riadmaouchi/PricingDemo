using System.Security.Claims;
using Gateway.Authentication;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.Extensions.Configuration;

namespace Gateway.Tests;

public sealed class BackendForFrontendSessionTests
{
    [Theory]
    [InlineData("/chains/BTC?expiry=2026-12-25", "/chains/BTC?expiry=2026-12-25")]
    [InlineData("/", "/")]
    [InlineData(null, "/")]
    [InlineData("", "/")]
    [InlineData("chains/BTC", "/")]
    [InlineData("//evil.example/path", "/")]
    [InlineData("https://evil.example/", "/")]
    [InlineData("/chains/<script>", "/")]
    public void Sign_in_returns_only_to_a_path_of_the_desk_itself(string? returnUrl, string redirect) =>
        BackendForFrontendAuthentication.SafeLocalReturnUrl(returnUrl).ShouldBe(redirect);

    [Fact]
    public void A_signed_in_user_is_described_by_subject_name_and_sorted_desk_roles()
    {
        var context = new DefaultHttpContext
        {
            User = new ClaimsPrincipal(new ClaimsIdentity(
                [new Claim("sub", "trader-1"), new Claim("name", "Ada Trader"), new Claim("preferred_username", "ada"), new Claim(DeskRoles.ClaimType, "trader"), new Claim(DeskRoles.ClaimType, "client")],
                "cookie")),
        };

        var user = BackendForFrontendAuthentication.DescribeSignedInUser(context, new ConfigurationBuilder().Build()).Result.ShouldBeOfType<Ok<SignedInUser>>().Value!;

        user.Subject.ShouldBe("trader-1");
        user.DisplayName.ShouldBe("Ada Trader");
        user.DeskRoles.ShouldBe(["client", "trader"]);
    }

    [Theory]
    [InlineData("trader", null, "true", true)]
    [InlineData("trader", null, null, false)]
    [InlineData("client", null, "true", false)]
    [InlineData("trader", "Client", "true", false)]
    public void The_assistant_is_offered_to_the_traders_of_the_cockpit_once_deployed(string role, string? audience, string? offered, bool offers)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Gateway:Audience"] = audience, ["Gateway:OffersAssistant"] = offered })
            .Build();
        var context = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "ada"), new Claim(DeskRoles.ClaimType, role)], "cookie")) };

        BackendForFrontendAuthentication.DescribeSignedInUser(context, configuration).Result.ShouldBeOfType<Ok<SignedInUser>>().Value!.OffersAssistant.ShouldBe(offers);
    }

    [Theory]
    [InlineData("Client", null, true)]
    [InlineData("Client", "true", true)]
    [InlineData("Client", "false", false)]
    [InlineData(null, "true", false)]
    public void The_simple_mode_is_offered_on_the_client_site_until_it_is_turned_off(string? audience, string? offered, bool offers)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?> { ["Gateway:Audience"] = audience, ["ClientSite:OffersSimpleMode"] = offered })
            .Build();
        var context = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "ada")], "cookie")) };

        BackendForFrontendAuthentication.DescribeSignedInUser(context, configuration).Result.ShouldBeOfType<Ok<SignedInUser>>().Value!.OffersSimpleMode.ShouldBe(offers);
    }

    [Fact]
    public void A_user_without_a_name_is_described_by_their_username_and_nobody_signed_in_by_no_content()
    {
        var withUsername = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("preferred_username", "ada")], "cookie")) };
        var described = BackendForFrontendAuthentication.DescribeSignedInUser(withUsername, new ConfigurationBuilder().Build()).Result.ShouldBeOfType<Ok<SignedInUser>>().Value!;
        described.DisplayName.ShouldBe("ada");
        described.Subject.ShouldBe(string.Empty);
        described.DeskRoles.ShouldBeEmpty();

        var anonymous = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity()) };
        BackendForFrontendAuthentication.DescribeSignedInUser(anonymous, new ConfigurationBuilder().Build()).Result.ShouldBeOfType<NoContent>();

        var withoutAnyName = new DefaultHttpContext { User = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "s")], "cookie")) };
        BackendForFrontendAuthentication.DescribeSignedInUser(withoutAnyName, new ConfigurationBuilder().Build()).Result.ShouldBeOfType<Ok<SignedInUser>>().Value!.DisplayName.ShouldBe(string.Empty);
    }

    [Theory]
    [InlineData("/api/positions/", 403, null)]
    [InlineData("/bff/chain-layout", 401, null)]
    [InlineData("/chains/BTC", 200, "https://identity.example/auth")]
    public async Task An_expired_session_answers_desk_calls_with_their_status_and_sends_pages_to_sign_in(string path, int status, string? location)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        var redirect = new RedirectContext<CookieAuthenticationOptions>(
            context,
            new AuthenticationScheme(CookieAuthenticationDefaults.AuthenticationScheme, null, typeof(CookieAuthenticationHandler)),
            new CookieAuthenticationOptions(),
            new AuthenticationProperties(),
            "https://identity.example/auth");

        await BackendForFrontendAuthentication.RejectApiCallsInsteadOfRedirecting(redirect, path.StartsWith("/api", StringComparison.Ordinal) ? 403 : 401);

        context.Response.StatusCode.ShouldBe(location is null ? status : 302);
        context.Response.Headers.Location.ToString().ShouldBe(location ?? string.Empty);
        context.Response.ContentType.ShouldBe(location is null ? RefusedCalls.MediaType : null);
    }

    [Theory]
    [InlineData("/bff/favourite-chains/BTC", true)]
    [InlineData("/bff/pricing-sheets", true)]
    [InlineData("/bff/desk-layout", true)]
    [InlineData("/bff/chain-layout", true)]
    [InlineData("/bff/workspaces", true)]
    [InlineData("/bff/handover-notes", true)]
    [InlineData("/bff/seen-guides", true)]
    [InlineData("/bff/chain-layouts", false)]
    [InlineData("/bff/user", false)]
    [InlineData("/", false)]
    public void Desk_preferences_are_the_per_user_stores_of_the_gateway(string path, bool isPreference) =>
        BackendForFrontendAuthentication.IsDeskPreference(path).ShouldBe(isPreference);
}
