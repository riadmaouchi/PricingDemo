using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace Gateway.Authentication;

public static class DeskRolesRefresh
{
    private const string AccessTokenName = "access_token";
    private const string RefreshTokenName = "refresh_token";
    private const string IdentityTokenName = "id_token";

    public const string CheckedAtClaimType = "desk_roles_checked_at";
    public const string SessionStartedAtClaimType = "desk_session_started_at";
    public static readonly TimeSpan SessionLifetime = TimeSpan.FromHours(12);
    public static readonly TimeSpan StaleRolesGrace = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);

    public enum RolesCheck
    {
        Read,
        Refused,
        Unreachable,
    }

    public static DateTimeOffset? SessionStartOf(ClaimsPrincipal user) => InstantOf(user, SessionStartedAtClaimType);

    public static DateTimeOffset? SessionEndOf(ClaimsPrincipal user) => SessionStartOf(user) + SessionLifetime;

    public static bool IsPastSessionLifetime(ClaimsPrincipal user, DateTimeOffset now) => SessionEndOf(user) is { } end && now >= end;

    public static bool KeepsStaleRoles(ClaimsPrincipal user, DateTimeOffset now) =>
        !ShouldSignInAgain(user) && InstantOf(user, CheckedAtClaimType) is { } checkedAt && now - checkedAt < StaleRolesGrace;

    public static ClaimsPrincipal StartingSession(ClaimsPrincipal user, DateTimeOffset now)
    {
        if (SessionStartOf(user) is not null || user.Identity is not ClaimsIdentity identity)
        {
            return user;
        }

        identity.AddClaim(new Claim(SessionStartedAtClaimType, now.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)));
        return user;
    }

    public static RolesCheck Concluded(RolesCheck userInfo, RolesCheck? tokenRefresh)
    {
        if (userInfo == RolesCheck.Read)
        {
            return RolesCheck.Read;
        }

        var isRefused = tokenRefresh == RolesCheck.Refused || (tokenRefresh is null && userInfo == RolesCheck.Refused);
        return isRefused ? RolesCheck.Refused : RolesCheck.Unreachable;
    }

    private static DateTimeOffset? InstantOf(ClaimsPrincipal user, string claimType) =>
        long.TryParse(user.FindFirst(claimType)?.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds)
            ? DateTimeOffset.FromUnixTimeSeconds(seconds)
            : null;

    public static bool IsDue(ClaimsPrincipal user, DateTimeOffset now) =>
        InstantOf(user, CheckedAtClaimType) is not { } checkedAt || now - checkedAt >= Interval;

    public static ClaimsPrincipal WithDeskRoles(ClaimsPrincipal user, IEnumerable<string> deskRoles, DateTimeOffset now)
    {
        var identity = new ClaimsIdentity(
            user.Claims.Where(claim => claim.Type is not (DeskRoles.ClaimType or CheckedAtClaimType)),
            user.Identity?.AuthenticationType,
            "name",
            DeskRoles.ClaimType);
        foreach (var role in deskRoles.Distinct(StringComparer.Ordinal))
        {
            identity.AddClaim(new Claim(DeskRoles.ClaimType, role));
        }

        identity.AddClaim(new Claim(CheckedAtClaimType, now.ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)));
        return new ClaimsPrincipal(identity);
    }

    public static bool ShouldSignInAgain(ClaimsPrincipal user) => !user.HasClaim(claim => claim.Type == DeskRoles.ClaimType);

    public static string[] DeskRolesOf(JsonElement userInfo) =>
        userInfo.TryGetProperty(DeskRoles.ClaimType, out var roles) && roles.ValueKind == JsonValueKind.Array
            ? [.. roles.EnumerateArray().Where(role => role.ValueKind == JsonValueKind.String).Select(role => role.GetString()!)]
            : [];

    private static void CapTheCookieAtTheSessionEnd(CookieValidatePrincipalContext context, ClaimsPrincipal user)
    {
        if (SessionEndOf(user) is { } sessionEnd && (context.Properties.ExpiresUtc is not { } expires || expires > sessionEnd))
        {
            context.Properties.ExpiresUtc = sessionEnd;
            context.ShouldRenew = true;
        }
    }

    public static async Task RefreshWhenDueAsync(CookieValidatePrincipalContext context, DeskRolesSource source = DeskRolesSource.UserInfo)
    {
        var services = context.HttpContext.RequestServices;
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow();
        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(DeskRolesRefresh));
        if (context.Principal is not { } user)
        {
            return;
        }

        if (IsPastSessionLifetime(user, now))
        {
            LogSessionLifetimeReached(logger, user.FindFirst("sub")?.Value);
            await SignOutAsync(context);
            return;
        }

        CapTheCookieAtTheSessionEnd(context, user);
        if (!IsDue(user, now))
        {
            return;
        }

        var openIdConnect = services.GetRequiredService<IOptionsMonitor<OpenIdConnectOptions>>().Get(OpenIdConnectDefaults.AuthenticationScheme);
        if (openIdConnect.ConfigurationManager is not { } configurationManager)
        {
            return;
        }

        var configuration = await configurationManager.GetConfigurationAsync(context.HttpContext.RequestAborted);
        var (deskRoles, check) = source == DeskRolesSource.IdentityToken
            ? await RolesOfARenewedIdentityTokenAsync(context, user, openIdConnect, configuration.TokenEndpoint, now)
            : await RolesOfUserInfoAsync(context, openIdConnect, configuration, now);
        if (deskRoles is null)
        {
            await CloseUnlessRolesAreRecentAsync(context, user, check, now, logger);
            return;
        }

        context.ReplacePrincipal(WithDeskRoles(user, deskRoles, now));
        context.ShouldRenew = true;
    }

    private static async Task<(string[]? DeskRoles, RolesCheck Check)> RolesOfARenewedIdentityTokenAsync(
        CookieValidatePrincipalContext context,
        ClaimsPrincipal user,
        OpenIdConnectOptions openIdConnect,
        string tokenEndpoint,
        DateTimeOffset now)
    {
        var (refreshed, check) = await RefreshedTokensAsync(openIdConnect, tokenEndpoint, context.Properties.GetTokenValue(RefreshTokenName), now, context.HttpContext.RequestAborted);
        if (refreshed is null)
        {
            return (null, check);
        }

        var deskRoles = IdentityTokenDeskRoles.ReadFor(user, refreshed.FirstOrDefault(token => token.Name == IdentityTokenName)?.Value);
        if (deskRoles is null)
        {
            return (null, RolesCheck.Unreachable);
        }

        context.Properties.StoreTokens(refreshed);
        return (deskRoles, RolesCheck.Read);
    }

    private static async Task<(string[]? DeskRoles, RolesCheck Check)> RolesOfUserInfoAsync(
        CookieValidatePrincipalContext context,
        OpenIdConnectOptions openIdConnect,
        OpenIdConnectConfiguration configuration,
        DateTimeOffset now)
    {
        var cancellationToken = context.HttpContext.RequestAborted;
        var (deskRoles, userInfoCheck) = await UserInfoAsync(openIdConnect, configuration.UserInfoEndpoint, context.Properties.GetTokenValue(AccessTokenName), cancellationToken);
        if (deskRoles is not null)
        {
            return (deskRoles, RolesCheck.Read);
        }

        var (refreshed, refreshCheck) = await RefreshedTokensAsync(openIdConnect, configuration.TokenEndpoint, context.Properties.GetTokenValue(RefreshTokenName), now, cancellationToken);
        if (refreshed is not null)
        {
            context.Properties.StoreTokens(refreshed);
            (deskRoles, userInfoCheck) = await UserInfoAsync(openIdConnect, configuration.UserInfoEndpoint, context.Properties.GetTokenValue(AccessTokenName), cancellationToken);
        }

        return (deskRoles, Concluded(userInfoCheck, refreshCheck));
    }

    private static async Task CloseUnlessRolesAreRecentAsync(CookieValidatePrincipalContext context, ClaimsPrincipal user, RolesCheck check, DateTimeOffset now, ILogger logger)
    {
        var subject = user.FindFirst("sub")?.Value;
        if (check == RolesCheck.Refused)
        {
            LogSessionRevoked(logger, subject);
            if (subject is not null)
            {
                await context.HttpContext.RequestServices.GetRequiredService<IRevokedDeskSessions>().RevokeAsync(subject, SessionLifetime, context.HttpContext.RequestAborted);
            }

            await SignOutAsync(context);
        }
        else if (!KeepsStaleRoles(user, now))
        {
            LogRolesUnreadable(logger, subject);
            await SignOutAsync(context);
        }
    }

    private static async Task SignOutAsync(CookieValidatePrincipalContext context)
    {
        context.RejectPrincipal();
        await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
    }

    public static RolesCheck CheckOf(HttpStatusCode status) => status switch
    {
        _ when (int)status is >= 200 and < 300 => RolesCheck.Read,
        HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => RolesCheck.Refused,
        _ => RolesCheck.Unreachable,
    };

    private static async Task<(string[]? DeskRoles, RolesCheck Check)> UserInfoAsync(OpenIdConnectOptions openIdConnect, string userInfoEndpoint, string? accessToken, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(accessToken))
        {
            return (null, RolesCheck.Refused);
        }

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, userInfoEndpoint);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
            using var response = await openIdConnect.Backchannel.SendAsync(request, cancellationToken);
            var check = CheckOf(response.StatusCode);
            if (check != RolesCheck.Read)
            {
                return (null, check);
            }

            using var userInfo = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
            return (DeskRolesOf(userInfo.RootElement), check);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return (null, RolesCheck.Unreachable);
        }
    }

    private static async Task<(AuthenticationToken[]? Tokens, RolesCheck Check)> RefreshedTokensAsync(
        OpenIdConnectOptions openIdConnect,
        string tokenEndpoint,
        string? refreshToken,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(refreshToken))
        {
            return (null, RolesCheck.Refused);
        }

        try
        {
            return await RequestedTokensAsync(openIdConnect, tokenEndpoint, refreshToken, now, cancellationToken);
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException && !cancellationToken.IsCancellationRequested)
        {
            return (null, RolesCheck.Unreachable);
        }
    }

    private static async Task<(AuthenticationToken[]? Tokens, RolesCheck Check)> RequestedTokensAsync(
        OpenIdConnectOptions openIdConnect,
        string tokenEndpoint,
        string refreshToken,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, tokenEndpoint);
        request.Content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = RefreshTokenName,
            [RefreshTokenName] = refreshToken,
            ["client_id"] = openIdConnect.ClientId ?? string.Empty,
            ["client_secret"] = openIdConnect.ClientSecret ?? string.Empty,
        });
        using var response = await openIdConnect.Backchannel.SendAsync(request, cancellationToken);
        var check = CheckOf(response.StatusCode);
        if (check != RolesCheck.Read)
        {
            return (null, check);
        }

        using var tokens = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
        return TokensOf(tokens.RootElement, now) is { } renewed ? (renewed, RolesCheck.Read) : (null, RolesCheck.Unreachable);
    }

    public static AuthenticationToken[]? TokensOf(JsonElement tokenResponse, DateTimeOffset now)
    {
        if (!tokenResponse.TryGetProperty(AccessTokenName, out var accessToken) || accessToken.GetString() is not { Length: > 0 } access)
        {
            return null;
        }

        var tokens = new List<AuthenticationToken> { new() { Name = AccessTokenName, Value = access } };
        if (tokenResponse.TryGetProperty(RefreshTokenName, out var refreshToken) && refreshToken.GetString() is { Length: > 0 } refresh)
        {
            tokens.Add(new AuthenticationToken { Name = RefreshTokenName, Value = refresh });
        }

        if (tokenResponse.TryGetProperty(IdentityTokenName, out var identityToken) && identityToken.GetString() is { Length: > 0 } identity)
        {
            tokens.Add(new AuthenticationToken { Name = IdentityTokenName, Value = identity });
        }

        tokens.Add(new AuthenticationToken { Name = "token_type", Value = "Bearer" });
        if (tokenResponse.TryGetProperty("expires_in", out var expiresIn) && expiresIn.TryGetInt32(out var seconds))
        {
            tokens.Add(new AuthenticationToken { Name = "expires_at", Value = now.AddSeconds(seconds).ToString("o", CultureInfo.InvariantCulture) });
        }

        return [.. tokens];
    }

    private static readonly Action<ILogger, string?, Exception?> RolesUnreadable = LoggerMessage.Define<string?>(
        LogLevel.Warning,
        new EventId(1, nameof(RolesUnreadable)),
        "Desk roles of {Subject} could not be read from the identity provider for too long; the session is closed so the user signs in again");

    private static void LogRolesUnreadable(ILogger logger, string? subject) => RolesUnreadable(logger, subject, null);

    private static readonly Action<ILogger, string?, Exception?> SessionRevoked = LoggerMessage.Define<string?>(
        LogLevel.Warning,
        new EventId(2, nameof(SessionRevoked)),
        "The identity provider refused the tokens of {Subject}; the session is closed and its hub connections refused");

    private static void LogSessionRevoked(ILogger logger, string? subject) => SessionRevoked(logger, subject, null);

    private static readonly Action<ILogger, string?, Exception?> SessionLifetimeReached = LoggerMessage.Define<string?>(
        LogLevel.Information,
        new EventId(3, nameof(SessionLifetimeReached)),
        "Session of {Subject} reached its absolute lifetime; the user signs in again");

    private static void LogSessionLifetimeReached(ILogger logger, string? subject) => SessionLifetimeReached(logger, subject, null);
}
