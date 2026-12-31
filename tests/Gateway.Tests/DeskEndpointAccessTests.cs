using Gateway.Authentication;
using Gateway.DeskExperience;
using Gateway.DeskPreferences;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace Gateway.Tests;

public sealed class DeskEndpointAccessTests
{
    private static List<RouteEndpoint> EndpointsOf(Action<IEndpointRouteBuilder> map)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Services.AddSingleton<TimeProvider>(TestClock.Current);
        builder.Services.AddSingleton<DeskExperienceMetrics>();
        builder.Services.AddSingleton<BrowserFailureCounts>();
        builder.Services.AddSingleton(Substitute.For<IFavouriteChainBook>());
        var app = builder.Build();
        map(app);
        return [.. ((IEndpointRouteBuilder)app).DataSources.SelectMany(source => source.Endpoints).OfType<RouteEndpoint>()];
    }

    private static RouteEndpoint EndpointOf(IEnumerable<RouteEndpoint> endpoints, string method, string path) =>
        endpoints.Single(endpoint => endpoint.RoutePattern.RawText == path && endpoint.Metadata.GetMetadata<HttpMethodMetadata>()?.HttpMethods.Contains(method) is true);

    private static string? AccessTo(RouteEndpoint endpoint)
    {
        if (endpoint.Metadata.GetMetadata<IAllowAnonymous>() is not null)
        {
            return "anyone";
        }

        return endpoint.Metadata.GetMetadata<IAuthorizeData>() is { } authorize ? authorize.Policy ?? "signed in" : null;
    }

    [Theory]
    [InlineData("GET", PricingSheetEndpoints.Path, DeskRoles.TraderPolicy)]
    [InlineData("PUT", PricingSheetEndpoints.Path, DeskRoles.TraderPolicy)]
    [InlineData("GET", DeskLayoutEndpoints.Path, DeskRoles.TraderPolicy)]
    [InlineData("PUT", DeskLayoutEndpoints.Path, DeskRoles.TraderPolicy)]
    [InlineData("GET", HandoverNoteEndpoints.Path, DeskRoles.TraderPolicy)]
    [InlineData("POST", HandoverNoteEndpoints.Path, DeskRoles.TraderPolicy)]
    [InlineData("GET", FavouriteChainEndpoints.Path, "signed in")]
    [InlineData("PUT", FavouriteChainEndpoints.Path, "signed in")]
    [InlineData("GET", ChainLayoutEndpoints.Path, "signed in")]
    [InlineData("PUT", ChainLayoutEndpoints.Path, "signed in")]
    [InlineData("GET", WorkspaceEndpoints.Path, "signed in")]
    [InlineData("PUT", WorkspaceEndpoints.Path, "signed in")]
    [InlineData("GET", SeenGuideEndpoints.Path, "signed in")]
    [InlineData("PUT", SeenGuideEndpoints.Path, "signed in")]
    [InlineData("POST", WebVitalEndpoints.Path, "signed in")]
    [InlineData("POST", ScreenDelayEndpoints.Path, "signed in")]
    [InlineData("POST", BrowserFailureEndpoints.Path, "signed in")]
    [InlineData("GET", ScreenDelayEndpoints.ClockPath, "signed in")]
    [InlineData("GET", "/bff/login", "anyone")]
    [InlineData("GET", "/bff/user", "anyone")]
    [InlineData("POST", "/bff/logout", "signed in")]
    public void Each_desk_endpoint_is_served_to_those_it_is_for(string method, string path, string access)
    {
        var endpoints = EndpointsOf(routes =>
        {
            routes.MapBackendForFrontendEndpoints();
            routes.MapPricingSheetEndpoints();
            routes.MapDeskLayoutEndpoints();
            routes.MapHandoverNoteEndpoints();
            routes.MapFavouriteChainEndpoints();
            routes.MapChainLayoutEndpoints();
            routes.MapWorkspaceEndpoints();
            routes.MapSeenGuideEndpoints();
            routes.MapWebVitalEndpoints();
            routes.MapScreenDelayEndpoints();
            routes.MapBrowserFailureEndpoints();
        });

        AccessTo(EndpointOf(endpoints, method, path)).ShouldBe(access);
    }

    private static async Task<IAuthenticationService> AnswerOf(string method, string path, string query = "")
    {
        var authentication = Substitute.For<IAuthenticationService>();
        var context = new DefaultHttpContext { RequestServices = new ServiceCollection().AddLogging().AddSingleton(authentication).BuildServiceProvider() };
        context.Request.Method = method;
        context.Request.QueryString = new QueryString(query);

        await EndpointOf(EndpointsOf(routes => routes.MapBackendForFrontendEndpoints()), method, path).RequestDelegate!(context);
        return authentication;
    }

    [Theory]
    [InlineData("?returnUrl=%2Fpositions", "/positions")]
    [InlineData("?returnUrl=https%3A%2F%2Felsewhere.test", "/")]
    [InlineData("", "/")]
    public async Task Signing_in_sends_the_user_back_to_the_page_of_the_desk_they_came_from(string query, string returnsTo)
    {
        var authentication = await AnswerOf("GET", "/bff/login", query);

        await authentication.Received(1).ChallengeAsync(Arg.Any<HttpContext>(), Arg.Any<string?>(), Arg.Is<AuthenticationProperties?>(properties => properties!.RedirectUri == returnsTo));
    }

    [Theory]
    [InlineData(CookieAuthenticationDefaults.AuthenticationScheme)]
    [InlineData(OpenIdConnectDefaults.AuthenticationScheme)]
    public async Task Signing_out_ends_the_desk_session_and_the_one_of_the_identity_provider(string scheme)
    {
        var authentication = await AnswerOf("POST", "/bff/logout");

        await authentication.Received(1).SignOutAsync(Arg.Any<HttpContext>(), scheme, Arg.Is<AuthenticationProperties?>(properties => properties!.RedirectUri == "/"));
    }
}
