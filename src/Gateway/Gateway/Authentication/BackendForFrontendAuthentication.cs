using Duende.AccessTokenManagement.OpenIdConnect;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Gateway.Authentication;

public static class BackendForFrontendAuthentication
{
    private const string AntiForgeryHeaderName = "X-CSRF";
    private const string AntiForgeryHeaderValue = "1";
    public const string CockpitSessionCookieName = "__Host-pricing-session";
    public const string ClientSiteSessionCookieName = "__Host-pricing-client-session";

    public static string SessionCookieNameOf(GatewayAudience audience) =>
        audience == GatewayAudience.Client ? ClientSiteSessionCookieName : CockpitSessionCookieName;

    public static void AddBackendForFrontendAuthentication(this IHostApplicationBuilder builder)
    {
        var settings = builder.Configuration.GetSection(GatewayAuthenticationOptions.ConfigurationSectionName).Get<GatewayAuthenticationOptions>()
            ?? new GatewayAuthenticationOptions();
        builder.Services
            .AddAuthentication(options =>
            {
                options.DefaultScheme = CookieAuthenticationDefaults.AuthenticationScheme;
                options.DefaultChallengeScheme = OpenIdConnectDefaults.AuthenticationScheme;
            })
            .AddCookie(options =>
            {
                options.Cookie.Name = SessionCookieNameOf(DeskAudience.Of(builder.Configuration));
                options.Cookie.HttpOnly = true;
                options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
                options.Cookie.SameSite = SameSiteMode.Strict;
                options.SlidingExpiration = true;
                options.ExpireTimeSpan = TimeSpan.FromHours(8);
                options.Events.OnRedirectToLogin = context => RejectApiCallsInsteadOfRedirecting(context, StatusCodes.Status401Unauthorized);
                options.Events.OnRedirectToAccessDenied = context => RejectApiCallsInsteadOfRedirecting(context, StatusCodes.Status403Forbidden);
                options.Events.OnValidatePrincipal = context => DeskRolesRefresh.RefreshWhenDueAsync(context, settings.DeskRolesFrom);
                options.Events.OnSigningIn = StartDeskSessionAsync;
            })
            .AddOpenIdConnect(options =>
            {
                options.Authority = settings.Authority;
                if (!string.IsNullOrWhiteSpace(settings.MetadataAddress))
                {
                    options.MetadataAddress = settings.MetadataAddress;
                    options.TokenValidationParameters.ValidIssuer = settings.Authority;
                }

                options.ClientId = settings.ClientId;
                options.ClientSecret = settings.ClientSecret;
                options.RequireHttpsMetadata = settings.RequireHttpsMetadata;
                options.ResponseType = "code";
                options.UsePkce = true;
                options.SaveTokens = true;
                options.GetClaimsFromUserInfoEndpoint = settings.DeskRolesFrom == DeskRolesSource.UserInfo;
                options.MapInboundClaims = false;
                options.Scope.Clear();
                foreach (var scope in settings.ScopesFor(DeskAudience.Of(builder.Configuration)))
                {
                    options.Scope.Add(scope);
                }

                options.Events.OnRedirectToIdentityProvider = AnswerDeskCallsInsteadOfSigningIn;
                if (settings.DeskRolesFrom == DeskRolesSource.IdentityToken)
                {
                    options.Events.OnTokenValidated = IdentityTokenDeskRoles.GiveToTheSessionAsync;
                }
            });
        builder.Services.AddOpenIdConnectAccessTokenManagement();
        builder.Services.AddAuthorizationBuilder().AddDeskRolePolicies();
    }

    private static async Task StartDeskSessionAsync(CookieSigningInContext context)
    {
        if (context.Principal is not { } user)
        {
            return;
        }

        var services = context.HttpContext.RequestServices;
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow();
        var isNewSession = DeskRolesRefresh.SessionStartOf(user) is null;
        context.Principal = DeskRolesRefresh.StartingSession(user, now);
        context.Properties.ExpiresUtc = DeskRolesRefresh.SessionEndOf(context.Principal);
        if (isNewSession && user.FindFirst("sub")?.Value is { } subject)
        {
            await services.GetRequiredService<IRevokedDeskSessions>().ForgetAsync(subject, context.HttpContext.RequestAborted);
        }
    }

    public static IEndpointRouteBuilder MapBackendForFrontendEndpoints(this IEndpointRouteBuilder endpoints)
    {
        var session = endpoints.MapGroup("/bff");
        session.MapGet("/login", (string? returnUrl) => TypedResults.Challenge(new AuthenticationProperties { RedirectUri = SafeLocalReturnUrl(returnUrl) }))
            .AllowAnonymous();
        session.MapPost("/logout", () => TypedResults.SignOut(
                new AuthenticationProperties { RedirectUri = "/" },
                [CookieAuthenticationDefaults.AuthenticationScheme, OpenIdConnectDefaults.AuthenticationScheme]))
            .RequireAuthorization();
        session.MapGet("/user", DescribeSignedInUser).AllowAnonymous();
        return endpoints;
    }

    public static void UseAntiForgeryHeaderOnApiCalls(this IApplicationBuilder app)
    {
        app.Use(async (context, next) =>
        {
            var isProtectedPath = context.Request.Path.StartsWithSegments("/api")
                                  || context.Request.Path.StartsWithSegments("/bff/logout")
                                  || IsDeskPreference(context.Request.Path)
                                  || IsDeskMeasurement(context.Request.Path);
            if (isProtectedPath && context.Request.Headers[AntiForgeryHeaderName] != AntiForgeryHeaderValue)
            {
                context.Response.StatusCode = StatusCodes.Status400BadRequest;
                return;
            }

            await next(context);
        });
    }

    internal static Results<Ok<SignedInUser>, NoContent> DescribeSignedInUser(HttpContext context, IConfiguration configuration) =>
        context.User.Identity?.IsAuthenticated == true
            ? TypedResults.Ok(new SignedInUser(
                context.User.FindFirst("sub")?.Value ?? string.Empty,
                context.User.FindFirst("name")?.Value ?? context.User.FindFirst("preferred_username")?.Value ?? string.Empty,
                [.. context.User.FindAll(DeskRoles.ClaimType).Select(claim => claim.Value).Order(StringComparer.Ordinal)],
                DeskAudience.OffersAssistant(configuration) && context.User.HasClaim(DeskRoles.ClaimType, DeskRoles.Trader),
                DeskAudience.OffersSimpleMode(configuration)))
            : TypedResults.NoContent();

    internal static string SafeLocalReturnUrl(string? returnUrl) =>
        returnUrl is not null && Uri.IsWellFormedUriString(returnUrl, UriKind.Relative) && returnUrl.StartsWith('/') && !returnUrl.StartsWith("//", StringComparison.Ordinal)
            ? returnUrl
            : "/";

    public static Task AnswerDeskCallsInsteadOfSigningIn(RedirectContext context)
    {
        if (IsCalledByTheDesk(context.Request.Path))
        {
            context.HandleResponse();
            return RefusedCalls.AnswerAsync(context.HttpContext, StatusCodes.Status401Unauthorized);
        }

        return Task.CompletedTask;
    }

    public static bool IsDeskPreference(PathString path) =>
        path.StartsWithSegments("/bff/favourite-chains")
        || path.StartsWithSegments("/bff/pricing-sheets")
        || path.StartsWithSegments("/bff/desk-layout")
        || path.StartsWithSegments("/bff/chain-layout")
        || path.StartsWithSegments("/bff/workspaces")
        || path.StartsWithSegments("/bff/handover-notes")
        || path.StartsWithSegments("/bff/seen-guides");

    private static bool IsDeskMeasurement(PathString path) =>
        path.StartsWithSegments("/bff/web-vitals")
        || path.StartsWithSegments("/bff/screen-delays")
        || path.StartsWithSegments("/bff/browser-failures")
        || path.StartsWithSegments("/bff/clock");

    public static bool IsCalledByTheDesk(PathString path) =>
        path.StartsWithSegments("/api")
        || path.StartsWithSegments("/hubs")
        || IsDeskPreference(path)
        || IsDeskMeasurement(path);

    internal static Task RejectApiCallsInsteadOfRedirecting(RedirectContext<CookieAuthenticationOptions> context, int statusCode)
    {
        if (IsCalledByTheDesk(context.Request.Path))
        {
            return RefusedCalls.AnswerAsync(context.HttpContext, statusCode);
        }

        context.Response.Redirect(context.RedirectUri);
        return Task.CompletedTask;
    }
}
