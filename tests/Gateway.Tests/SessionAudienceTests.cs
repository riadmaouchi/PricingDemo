using Gateway.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace Gateway.Tests;

public sealed class SessionAudienceTests
{
    private static (CookieAuthenticationOptions Cookie, OpenIdConnectOptions OpenIdConnect) OptionsOf(string? audience)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Configuration["Authentication:Authority"] = "https://identity.example/realms/pricing";
        if (audience is not null)
        {
            builder.Configuration[DeskAudience.SettingName] = audience;
        }

        builder.AddBackendForFrontendAuthentication();
        var services = builder.Services.BuildServiceProvider();
        return (
            services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get(CookieAuthenticationDefaults.AuthenticationScheme),
            services.GetRequiredService<IOptionsMonitor<OpenIdConnectOptions>>().Get(OpenIdConnectDefaults.AuthenticationScheme));
    }

    [Fact]
    public void The_client_gateway_keeps_its_own_session_and_asks_only_for_the_scopes_of_the_client_site()
    {
        var (cookie, openIdConnect) = OptionsOf("Client");

        cookie.Cookie.Name.ShouldBe(BackendForFrontendAuthentication.ClientSiteSessionCookieName);
        openIdConnect.Scope.ShouldBe(GatewayAuthenticationOptions.ClientSiteScopes);
    }

    [Fact]
    public void The_cockpit_gateway_keeps_its_session_and_its_scopes()
    {
        var (cookie, openIdConnect) = OptionsOf(null);

        cookie.Cookie.Name.ShouldBe(BackendForFrontendAuthentication.CockpitSessionCookieName);
        openIdConnect.Scope.ShouldContain("positions.read");
    }
}
