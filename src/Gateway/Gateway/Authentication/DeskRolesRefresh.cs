using System.Globalization;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Extensions.Options;

namespace Gateway.Authentication;

public static class DeskRolesRefresh
{
    public const string CheckedAtClaimType = "desk_roles_checked_at";
    private static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);

    public static bool IsDue(ClaimsPrincipal user, DateTimeOffset now) =>
        !long.TryParse(user.FindFirst(CheckedAtClaimType)?.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var checkedAt)
        || now - DateTimeOffset.FromUnixTimeSeconds(checkedAt) >= Interval;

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

    public static async Task RefreshWhenDueAsync(CookieValidatePrincipalContext context)
    {
        var services = context.HttpContext.RequestServices;
        var now = services.GetRequiredService<TimeProvider>().GetUtcNow();
        if (context.Principal is not { } user || !IsDue(user, now))
        {
            return;
        }

        var logger = services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(DeskRolesRefresh));
        var openIdConnect = services.GetRequiredService<IOptionsMonitor<OpenIdConnectOptions>>().Get(OpenIdConnectDefaults.AuthenticationScheme);
        if (openIdConnect.ConfigurationManager is not { } configurationManager)
        {
            return;
        }

        var cancellationToken = context.HttpContext.RequestAborted;
        var configuration = await configurationManager.GetConfigurationAsync(cancellationToken);
        var userInfo = await UserInfoAsync(openIdConnect, configuration.UserInfoEndpoint, context.Properties.GetTokenValue("access_token"), cancellationToken);
        if (userInfo is null && await RefreshedTokensAsync(openIdConnect, configuration.TokenEndpoint, context.Properties.GetTokenValue("refresh_token"), now, cancellationToken) is { } refreshed)
        {
            context.Properties.StoreTokens(refreshed);
            userInfo = await UserInfoAsync(openIdConnect, configuration.UserInfoEndpoint, context.Properties.GetTokenValue("access_token"), cancellationToken);
        }

        if (userInfo is not { } readUserInfo)
        {
            if (ShouldSignInAgain(user))
            {
                LogRolesUnreadable(logger, user.FindFirst("sub")?.Value);
                context.RejectPrincipal();
                await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            }

            return;
        }

        using (readUserInfo)
        {
            context.ReplacePrincipal(WithDeskRoles(user, DeskRolesOf(readUserInfo.RootElement), now));
        }

        context.ShouldRenew = true;
    }

    private static async Task<JsonDocument?> UserInfoAsync(OpenIdConnectOptions openIdConnect, string userInfoEndpoint, string? accessToken, CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(accessToken))
        {
            return null;
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, userInfoEndpoint);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        using var response = await openIdConnect.Backchannel.SendAsync(request, cancellationToken);
        return response.IsSuccessStatusCode
            ? await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken)
            : null;
    }

    private static async Task<AuthenticationToken[]?> RefreshedTokensAsync(
        OpenIdConnectOptions openIdConnect,
        string tokenEndpoint,
        string? refreshToken,
        DateTimeOffset now,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(refreshToken))
        {
            return null;
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, tokenEndpoint);
        request.Content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "refresh_token",
            ["refresh_token"] = refreshToken,
            ["client_id"] = openIdConnect.ClientId ?? string.Empty,
            ["client_secret"] = openIdConnect.ClientSecret ?? string.Empty,
        });
        using var response = await openIdConnect.Backchannel.SendAsync(request, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            return null;
        }

        using var tokens = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
        return TokensOf(tokens.RootElement, now);
    }

    public static AuthenticationToken[]? TokensOf(JsonElement tokenResponse, DateTimeOffset now)
    {
        if (!tokenResponse.TryGetProperty("access_token", out var accessToken) || accessToken.GetString() is not { Length: > 0 } access)
        {
            return null;
        }

        var tokens = new List<AuthenticationToken> { new() { Name = "access_token", Value = access } };
        if (tokenResponse.TryGetProperty("refresh_token", out var refreshToken) && refreshToken.GetString() is { Length: > 0 } refresh)
        {
            tokens.Add(new AuthenticationToken { Name = "refresh_token", Value = refresh });
        }

        if (tokenResponse.TryGetProperty("id_token", out var identityToken) && identityToken.GetString() is { Length: > 0 } identity)
        {
            tokens.Add(new AuthenticationToken { Name = "id_token", Value = identity });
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
        "Desk roles of {Subject} could not be read from Keycloak; the session is closed so the user signs in again");

    private static void LogRolesUnreadable(ILogger logger, string? subject) => RolesUnreadable(logger, subject, null);
}
