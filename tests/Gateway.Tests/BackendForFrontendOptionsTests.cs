using System.Net;
using System.Security.Claims;
using Duende.AccessTokenManagement.OpenIdConnect;
using Gateway.Authentication;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using NSubstitute;

namespace Gateway.Tests;

public sealed class BackendForFrontendOptionsTests
{
    private const string Authority = "https://identity.example/realms/pricing";
    private static readonly DateTimeOffset SignInTime = new(2026, 12, 19, 9, 0, 0, TimeSpan.Zero);

    private static ServiceProvider ServicesWith(params (string Key, string Value)[] settings)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Configuration["Authentication:Authority"] = Authority;
        foreach (var (key, value) in settings)
        {
            builder.Configuration[key] = value;
        }

        builder.AddBackendForFrontendAuthentication();
        return builder.Services.BuildServiceProvider();
    }

    private static CookieAuthenticationOptions CookieOf(IServiceProvider services) =>
        services.GetRequiredService<IOptionsMonitor<CookieAuthenticationOptions>>().Get(CookieAuthenticationDefaults.AuthenticationScheme);

    private static OpenIdConnectOptions OpenIdConnectOf(IServiceProvider services) =>
        services.GetRequiredService<IOptionsMonitor<OpenIdConnectOptions>>().Get(OpenIdConnectDefaults.AuthenticationScheme);

    [Fact]
    public void The_session_cookie_is_out_of_reach_of_scripts_and_other_sites_and_slides_for_eight_hours()
    {
        var cookie = CookieOf(ServicesWith());

        cookie.Cookie.HttpOnly.ShouldBeTrue();
        cookie.Cookie.SecurePolicy.ShouldBe(CookieSecurePolicy.Always);
        cookie.Cookie.SameSite.ShouldBe(SameSiteMode.Strict);
        cookie.SlidingExpiration.ShouldBeTrue();
        cookie.ExpireTimeSpan.ShouldBe(TimeSpan.FromHours(8));
    }

    [Fact]
    public void Sign_in_uses_the_authorization_code_with_pkce_keeps_the_tokens_and_reads_claims_as_keycloak_names_them()
    {
        var openIdConnect = OpenIdConnectOf(ServicesWith(
            ("Authentication:ClientId", "desk-gateway"),
            ("Authentication:ClientSecret", "a-client-secret"),
            ("Authentication:RequireHttpsMetadata", "false"),
            ("Authentication:Scopes:0", "openid")));

        openIdConnect.Authority.ShouldBe(Authority);
        openIdConnect.ClientId.ShouldBe("desk-gateway");
        openIdConnect.ClientSecret.ShouldBe("a-client-secret");
        openIdConnect.RequireHttpsMetadata.ShouldBeFalse();
        openIdConnect.ResponseType.ShouldBe("code");
        openIdConnect.UsePkce.ShouldBeTrue();
        openIdConnect.SaveTokens.ShouldBeTrue();
        openIdConnect.GetClaimsFromUserInfoEndpoint.ShouldBeTrue();
        openIdConnect.MapInboundClaims.ShouldBeFalse();
        openIdConnect.Scope.ShouldBe(["openid"]);
    }

    [Fact]
    public async Task An_identity_provider_that_puts_roles_in_the_identity_token_gives_them_to_the_session_at_sign_in()
    {
        var openIdConnect = OpenIdConnectOf(ServicesWith(
            ("Authentication:DeskRolesFrom", "IdentityToken"),
            ("Authentication:ApiScopePrefix", "api://pricing/")));
        var context = new DefaultHttpContext
        {
            RequestServices = new ServiceCollection().AddSingleton<TimeProvider>(new FakeTimeProvider(SignInTime)).BuildServiceProvider(),
        };
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "ada"), new Claim("roles", "trader")], "oidc"));
        var scheme = new AuthenticationScheme(OpenIdConnectDefaults.AuthenticationScheme, null, typeof(OpenIdConnectHandler));
        var validated = new TokenValidatedContext(context, scheme, openIdConnect, user, new AuthenticationProperties());

        await openIdConnect.Events.OnTokenValidated(validated);

        validated.Principal!.HasClaim(DeskRoles.ClaimType, DeskRoles.Trader).ShouldBeTrue();
        DeskRolesRefresh.IsDue(validated.Principal, SignInTime.AddMinutes(4)).ShouldBeFalse();
        openIdConnect.GetClaimsFromUserInfoEndpoint.ShouldBeFalse();
        openIdConnect.Scope.ShouldContain("api://pricing/positions.read");
    }

    [Fact]
    public void Metadata_read_inside_the_cluster_still_validates_the_public_issuer()
    {
        var openIdConnect = OpenIdConnectOf(ServicesWith(
            ("Authentication:MetadataAddress", "http://keycloak:8080/realms/pricing/.well-known/openid-configuration"),
            ("Authentication:RequireHttpsMetadata", "false")));

        openIdConnect.MetadataAddress.ShouldBe("http://keycloak:8080/realms/pricing/.well-known/openid-configuration");
        openIdConnect.TokenValidationParameters.ValidIssuer.ShouldBe(Authority);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(" ")]
    public void Without_an_internal_metadata_address_the_metadata_comes_from_the_authority(string? metadataAddress)
    {
        var openIdConnect = OpenIdConnectOf(metadataAddress is null ? ServicesWith() : ServicesWith(("Authentication:MetadataAddress", metadataAddress)));

        openIdConnect.MetadataAddress.ShouldBe($"{Authority}/.well-known/openid-configuration");
        openIdConnect.TokenValidationParameters.ValidIssuer.ShouldBeNull();
    }

    [Fact]
    public async Task The_gateway_manages_user_tokens_and_knows_the_desk_role_policies()
    {
        var services = ServicesWith();

        services.GetService<IUserTokenManager>().ShouldNotBeNull();
        var policies = services.GetRequiredService<IAuthorizationPolicyProvider>();
        (await policies.GetPolicyAsync(DeskRoles.ClientPolicy)).ShouldNotBeNull();
        (await policies.GetPolicyAsync(DeskRoles.TraderPolicy)).ShouldNotBeNull();
    }

    [Fact]
    public async Task A_new_session_starts_now_ends_after_its_lifetime_and_lifts_an_earlier_revocation_of_its_user()
    {
        var revoked = Substitute.For<IRevokedDeskSessions>();
        var signingIn = SigningInOf(new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "trader-1")], "test")), revoked);

        await CookieOf(ServicesWith()).Events.OnSigningIn(signingIn);

        DeskRolesRefresh.SessionStartOf(signingIn.Principal!).ShouldBe(SignInTime);
        signingIn.Properties.ExpiresUtc.ShouldBe(SignInTime + DeskRolesRefresh.SessionLifetime);
        await revoked.Received(1).ForgetAsync("trader-1", Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_session_renewed_keeps_its_start_and_leaves_revocations_alone()
    {
        var revoked = Substitute.For<IRevokedDeskSessions>();
        var started = DeskRolesRefresh.StartingSession(new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "trader-1")], "test")), SignInTime.AddHours(-2));
        var signingIn = SigningInOf(started, revoked);

        await CookieOf(ServicesWith()).Events.OnSigningIn(signingIn);

        DeskRolesRefresh.SessionStartOf(signingIn.Principal!).ShouldBe(SignInTime.AddHours(-2));
        await revoked.DidNotReceive().ForgetAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task A_new_session_without_a_subject_has_no_revocation_to_lift()
    {
        var revoked = Substitute.For<IRevokedDeskSessions>();
        var signingIn = SigningInOf(new ClaimsPrincipal(new ClaimsIdentity([new Claim("name", "Ada")], "test")), revoked);

        await CookieOf(ServicesWith()).Events.OnSigningIn(signingIn);

        signingIn.Properties.ExpiresUtc.ShouldBe(SignInTime + DeskRolesRefresh.SessionLifetime);
        await revoked.DidNotReceive().ForgetAsync(Arg.Any<string>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task An_anonymous_visitor_is_told_nobody_is_signed_in()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.WebHost.UseTestServer();
        builder.Configuration["Authentication:Authority"] = Authority;
        builder.AddBackendForFrontendAuthentication();
        builder.Services.AddSingleton(Substitute.For<IRevokedDeskSessions>());
        await using var app = builder.Build();
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapBackendForFrontendEndpoints();
        await app.StartAsync(TestContext.Current.CancellationToken);
        using var client = app.GetTestClient();

        var user = await client.GetAsync(new Uri("/bff/user", UriKind.Relative), TestContext.Current.CancellationToken);
        var unknown = await client.GetAsync(new Uri("/bff/unknown", UriKind.Relative), TestContext.Current.CancellationToken);

        user.StatusCode.ShouldBe(HttpStatusCode.NoContent);
        unknown.StatusCode.ShouldBe(HttpStatusCode.NotFound);
    }

    private static CookieSigningInContext SigningInOf(ClaimsPrincipal user, IRevokedDeskSessions revoked)
    {
        var services = new ServiceCollection()
            .AddSingleton<TimeProvider>(new FakeTimeProvider(SignInTime))
            .AddSingleton(revoked)
            .BuildServiceProvider();
        var context = new DefaultHttpContext { RequestServices = services };
        return new CookieSigningInContext(
            context,
            new AuthenticationScheme(CookieAuthenticationDefaults.AuthenticationScheme, null, typeof(CookieAuthenticationHandler)),
            new CookieAuthenticationOptions(),
            user,
            new AuthenticationProperties(),
            new CookieOptions());
    }
}
