using System.Globalization;
using System.Net;
using System.Security.Claims;
using Gateway.Authentication;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Protocols;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;
using Microsoft.IdentityModel.Tokens;

namespace Gateway.Tests;

public sealed class DeskRolesRefreshFlowTests
{
    private const string UserInfoEndpoint = "https://keycloak.test/userinfo";
    private const string TokenEndpoint = "https://keycloak.test/token";
    private static readonly DateTimeOffset Now = new(2026, 12, 12, 12, 0, 0, TimeSpan.Zero);

    private sealed class Keycloak : HttpMessageHandler
    {
        public Queue<Func<HttpResponseMessage>> UserInfoAnswers { get; } = new();

        public Queue<Func<HttpResponseMessage>> TokenAnswers { get; } = new();

        public List<(string Uri, string? Authorization, string Body)> Requests { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add((
                request.RequestUri!.AbsoluteUri,
                request.Headers.Authorization?.ToString(),
                request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken)));
            var answers = request.RequestUri!.AbsoluteUri == TokenEndpoint ? TokenAnswers : UserInfoAnswers;
            return answers.Dequeue()();
        }
    }

    private sealed class RecordedSignOuts : IAuthenticationService
    {
        public int Count { get; private set; }

        public Task SignOutAsync(HttpContext context, string? scheme, AuthenticationProperties? properties)
        {
            Count++;
            return Task.CompletedTask;
        }

        public Task<AuthenticateResult> AuthenticateAsync(HttpContext context, string? scheme) => throw new NotSupportedException();

        public Task ChallengeAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) => throw new NotSupportedException();

        public Task ForbidAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) => throw new NotSupportedException();

        public Task SignInAsync(HttpContext context, string? scheme, ClaimsPrincipal principal, AuthenticationProperties? properties) => throw new NotSupportedException();
    }

    private sealed class RecordedRevocations : IRevokedDeskSessions
    {
        public List<string> Revoked { get; } = [];

        public Task RevokeAsync(string subject, TimeSpan lifetime, CancellationToken cancellationToken)
        {
            Revoked.Add(subject);
            return Task.CompletedTask;
        }

        public Task ForgetAsync(string subject, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<bool> IsRevokedAsync(string subject, CancellationToken cancellationToken) => Task.FromResult(Revoked.Contains(subject));
    }

    private sealed class OneScheme(OpenIdConnectOptions options) : IOptionsMonitor<OpenIdConnectOptions>
    {
        public OpenIdConnectOptions CurrentValue => options;

        public OpenIdConnectOptions Get(string? name) => options;

        public IDisposable? OnChange(Action<OpenIdConnectOptions, string?> listener) => null;
    }

    private sealed record Session(CookieValidatePrincipalContext Context, Keycloak Keycloak, RecordedSignOuts SignOuts, RecordedRevocations Revocations);

    private static HttpResponseMessage Answer(HttpStatusCode status, string body = "{}") => new(status) { Content = new StringContent(body) };

    private static string At(DateTimeOffset instant) => instant.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture);

    private static Session SessionOf(DateTimeOffset signedInAt, DateTimeOffset? rolesReadAt, params string[] roles)
    {
        var keycloak = new Keycloak();
        var signOuts = new RecordedSignOuts();
        var revocations = new RecordedRevocations();
        var openIdConnect = new OpenIdConnectOptions
        {
            ClientId = "pricing-gateway",
            ClientSecret = "gateway-secret",
            Backchannel = new HttpClient(keycloak),
            ConfigurationManager = new StaticConfigurationManager<OpenIdConnectConfiguration>(new OpenIdConnectConfiguration { UserInfoEndpoint = UserInfoEndpoint, TokenEndpoint = TokenEndpoint }),
        };
        var time = new FakeTimeProvider(Now);
        var services = new ServiceCollection()
            .AddSingleton<TimeProvider>(time)
            .AddSingleton<ILoggerFactory>(NullLoggerFactory.Instance)
            .AddSingleton<IOptionsMonitor<OpenIdConnectOptions>>(new OneScheme(openIdConnect))
            .AddSingleton<IAuthenticationService>(signOuts)
            .AddSingleton<IRevokedDeskSessions>(revocations)
            .BuildServiceProvider();
        var claims = new List<Claim> { new("sub", "ada"), new(DeskRolesRefresh.SessionStartedAtClaimType, At(signedInAt)) };
        claims.AddRange(roles.Select(role => new Claim(DeskRoles.ClaimType, role)));
        if (rolesReadAt is { } readAt)
        {
            claims.Add(new Claim(DeskRolesRefresh.CheckedAtClaimType, At(readAt)));
        }

        var properties = new AuthenticationProperties();
        properties.StoreTokens([new AuthenticationToken { Name = "access_token", Value = "access" }, new AuthenticationToken { Name = "refresh_token", Value = "refresh" }]);
        var ticket = new AuthenticationTicket(new ClaimsPrincipal(new ClaimsIdentity(claims, "cookie")), properties, CookieAuthenticationDefaults.AuthenticationScheme);
        var httpContext = new DefaultHttpContext { RequestServices = services };
        var scheme = new AuthenticationScheme(CookieAuthenticationDefaults.AuthenticationScheme, null, typeof(CookieAuthenticationHandler));
        return new Session(new CookieValidatePrincipalContext(httpContext, scheme, new CookieAuthenticationOptions(), ticket), keycloak, signOuts, revocations);
    }

    [Fact]
    public async Task Roles_read_from_keycloak_replace_the_session_roles_and_renew_the_cookie()
    {
        var session = SessionOf(Now.AddHours(-1), Now.AddMinutes(-10), "client");
        session.Keycloak.UserInfoAnswers.Enqueue(() => Answer(HttpStatusCode.OK, """{"desk_roles":["trader"]}"""));

        await DeskRolesRefresh.RefreshWhenDueAsync(session.Context);

        session.Context.Principal!.FindAll(DeskRoles.ClaimType).Select(claim => claim.Value).ShouldBe(["trader"]);
        session.Context.ShouldRenew.ShouldBeTrue();
        session.SignOuts.Count.ShouldBe(0);
    }

    [Fact]
    public async Task An_expired_access_token_is_renewed_before_the_roles_are_read()
    {
        var session = SessionOf(Now.AddHours(-1), Now.AddMinutes(-10), "client");
        session.Keycloak.UserInfoAnswers.Enqueue(() => Answer(HttpStatusCode.Unauthorized));
        session.Keycloak.TokenAnswers.Enqueue(() => Answer(HttpStatusCode.OK, """{"access_token":"renewed","refresh_token":"next","expires_in":300}"""));
        session.Keycloak.UserInfoAnswers.Enqueue(() => Answer(HttpStatusCode.OK, """{"desk_roles":["client"]}"""));

        await DeskRolesRefresh.RefreshWhenDueAsync(session.Context);

        session.Context.Properties.GetTokenValue("access_token").ShouldBe("renewed");
        session.Context.Principal!.HasClaim(DeskRoles.ClaimType, "client").ShouldBeTrue();
        session.Revocations.Revoked.ShouldBeEmpty();
    }

    [Fact]
    public async Task Roles_are_read_with_the_access_token_and_tokens_renewed_with_the_refresh_token_and_the_gateway_credentials()
    {
        var session = SessionOf(Now.AddHours(-1), Now.AddMinutes(-10), "client");
        session.Keycloak.UserInfoAnswers.Enqueue(() => Answer(HttpStatusCode.Unauthorized));
        session.Keycloak.TokenAnswers.Enqueue(() => Answer(HttpStatusCode.OK, """{"access_token":"renewed","expires_in":300}"""));
        session.Keycloak.UserInfoAnswers.Enqueue(() => Answer(HttpStatusCode.OK, """{"desk_roles":["client"]}"""));

        await DeskRolesRefresh.RefreshWhenDueAsync(session.Context);

        session.Keycloak.Requests.ShouldBe([
            (UserInfoEndpoint, "Bearer access", string.Empty),
            (TokenEndpoint, null, "grant_type=refresh_token&refresh_token=refresh&client_id=pricing-gateway&client_secret=gateway-secret"),
            (UserInfoEndpoint, "Bearer renewed", string.Empty),
        ]);
    }

    [Fact]
    public async Task A_keycloak_that_cannot_be_reached_keeps_recent_roles_without_revoking()
    {
        var session = SessionOf(Now.AddHours(-1), Now.AddMinutes(-10), "trader");
        session.Keycloak.UserInfoAnswers.Enqueue(() => throw new HttpRequestException("connection refused"));
        session.Keycloak.TokenAnswers.Enqueue(() => throw new TaskCanceledException("timed out"));

        await DeskRolesRefresh.RefreshWhenDueAsync(session.Context);

        session.Context.Principal!.HasClaim(DeskRoles.ClaimType, "trader").ShouldBeTrue();
        session.SignOuts.Count.ShouldBe(0);
        session.Revocations.Revoked.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_browser_that_leaves_while_its_roles_are_read_is_not_taken_for_an_outage()
    {
        var session = SessionOf(Now.AddHours(-1), Now.AddMinutes(-31), "trader");
        session.Context.HttpContext.RequestAborted = new CancellationToken(canceled: true);
        session.Keycloak.UserInfoAnswers.Enqueue(() => throw new TaskCanceledException("the browser left"));

        await Should.ThrowAsync<OperationCanceledException>(() => DeskRolesRefresh.RefreshWhenDueAsync(session.Context));

        (session.SignOuts.Count, session.Revocations.Revoked.Count).ShouldBe((0, 0));
    }

    [Fact]
    public async Task A_user_keycloak_refuses_is_signed_out_and_revoked_even_with_roles()
    {
        var session = SessionOf(Now.AddHours(-1), Now.AddMinutes(-10), "trader");
        session.Keycloak.UserInfoAnswers.Enqueue(() => Answer(HttpStatusCode.Unauthorized));
        session.Keycloak.TokenAnswers.Enqueue(() => Answer(HttpStatusCode.BadRequest, """{"error":"invalid_grant"}"""));

        await DeskRolesRefresh.RefreshWhenDueAsync(session.Context);

        session.Context.Principal.ShouldBeNull();
        session.SignOuts.Count.ShouldBe(1);
        session.Revocations.Revoked.ShouldBe(["ada"]);
    }

    [Fact]
    public async Task During_a_keycloak_outage_roles_read_recently_are_kept()
    {
        var session = SessionOf(Now.AddHours(-1), Now.AddMinutes(-10), "trader");
        session.Keycloak.UserInfoAnswers.Enqueue(() => throw new HttpRequestException("Keycloak is unreachable."));
        session.Keycloak.TokenAnswers.Enqueue(() => Answer(HttpStatusCode.ServiceUnavailable));

        await DeskRolesRefresh.RefreshWhenDueAsync(session.Context);

        session.Context.Principal!.HasClaim(DeskRoles.ClaimType, "trader").ShouldBeTrue();
        (session.SignOuts.Count, session.Revocations.Revoked.Count).ShouldBe((0, 0));
    }

    [Fact]
    public async Task A_keycloak_outage_longer_than_the_grace_signs_out_without_revoking()
    {
        var session = SessionOf(Now.AddHours(-1), Now.AddMinutes(-31), "trader");
        session.Keycloak.UserInfoAnswers.Enqueue(() => Answer(HttpStatusCode.ServiceUnavailable));
        session.Keycloak.TokenAnswers.Enqueue(() => throw new HttpRequestException("Keycloak is unreachable."));

        await DeskRolesRefresh.RefreshWhenDueAsync(session.Context);

        session.Context.Principal.ShouldBeNull();
        (session.SignOuts.Count, session.Revocations.Revoked.Count).ShouldBe((1, 0));
    }

    [Fact]
    public async Task A_session_past_its_lifetime_is_signed_out_without_calling_keycloak()
    {
        var session = SessionOf(Now.AddHours(-12), Now.AddMinutes(-1), "trader");

        await DeskRolesRefresh.RefreshWhenDueAsync(session.Context);

        session.Context.Principal.ShouldBeNull();
        session.SignOuts.Count.ShouldBe(1);
    }

    [Fact]
    public async Task A_recent_check_only_caps_the_cookie_at_the_end_of_the_session()
    {
        var session = SessionOf(Now.AddHours(-1), Now.AddMinutes(-1), "trader");
        session.Context.Properties.ExpiresUtc = Now.AddHours(20);

        await DeskRolesRefresh.RefreshWhenDueAsync(session.Context);

        session.Context.Properties.ExpiresUtc.ShouldBe(Now.AddHours(11));
        session.Context.ShouldRenew.ShouldBeTrue();
        session.Context.Principal!.HasClaim(DeskRoles.ClaimType, "trader").ShouldBeTrue();
    }

    private static string IdentityTokenOf(string subject, params string[] roles) =>
        new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Claims = new Dictionary<string, object> { ["sub"] = subject, ["roles"] = roles },
        });

    private static HttpResponseMessage RenewedWith(string identityToken) =>
        Answer(HttpStatusCode.OK, $$"""{"access_token":"renewed","refresh_token":"next","id_token":"{{identityToken}}","expires_in":300}""");

    [Fact]
    public async Task Roles_carried_by_the_identity_token_are_read_from_a_renewed_one_without_asking_user_info()
    {
        var session = SessionOf(Now.AddHours(-1), Now.AddMinutes(-10), "trader");
        session.Keycloak.TokenAnswers.Enqueue(() => RenewedWith(IdentityTokenOf("ada", "client")));

        await DeskRolesRefresh.RefreshWhenDueAsync(session.Context, DeskRolesSource.IdentityToken);

        session.Context.Principal!.FindAll(DeskRoles.ClaimType).Select(claim => claim.Value).ShouldBe(["client"]);
        session.Context.Properties.GetTokenValue("refresh_token").ShouldBe("next");
        session.Context.ShouldRenew.ShouldBeTrue();
        session.Keycloak.Requests.Select(request => request.Uri).ShouldBe([TokenEndpoint]);
    }

    [Fact]
    public async Task A_user_whose_refresh_token_is_refused_is_revoked_when_roles_come_from_the_identity_token()
    {
        var session = SessionOf(Now.AddHours(-1), Now.AddMinutes(-10), "trader");
        session.Keycloak.TokenAnswers.Enqueue(() => Answer(HttpStatusCode.BadRequest, """{"error":"invalid_grant"}"""));

        await DeskRolesRefresh.RefreshWhenDueAsync(session.Context, DeskRolesSource.IdentityToken);

        session.Context.Principal.ShouldBeNull();
        session.Revocations.Revoked.ShouldBe(["ada"]);
    }

    [Theory]
    [InlineData(-10, true)]
    [InlineData(-31, false)]
    public async Task The_identity_token_of_somebody_else_gives_no_role_and_only_recent_roles_are_kept(int rolesReadMinutesAgo, bool staysSignedIn)
    {
        var session = SessionOf(Now.AddHours(-1), Now.AddMinutes(rolesReadMinutesAgo), "client");
        session.Keycloak.TokenAnswers.Enqueue(() => RenewedWith(IdentityTokenOf("grace", "trader")));

        await DeskRolesRefresh.RefreshWhenDueAsync(session.Context, DeskRolesSource.IdentityToken);

        (session.Context.Principal is not null).ShouldBe(staysSignedIn);
        session.Context.Properties.GetTokenValue("access_token").ShouldBe("access");
        session.Context.Principal?.HasClaim(DeskRoles.ClaimType, "trader").ShouldBeFalse();
        session.Revocations.Revoked.ShouldBeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("not-a-token")]
    [InlineData("a.b.c")]
    public void An_unreadable_identity_token_gives_no_answer_about_roles(string? identityToken)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "ada")], "cookie"));

        IdentityTokenDeskRoles.ReadFor(user, identityToken).ShouldBeNull();
    }
}
