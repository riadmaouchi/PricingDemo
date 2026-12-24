using System.Security.Claims;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace Gateway.Authentication;

public static class IdentityTokenDeskRoles
{
    public const string RolesClaimType = "roles";

    public static Task GiveToTheSessionAsync(TokenValidatedContext context)
    {
        if (context.Principal is { } user)
        {
            var now = context.HttpContext.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow();
            context.Principal = DeskRolesRefresh.WithDeskRoles(user, user.FindAll(RolesClaimType).Select(claim => claim.Value), now);
        }

        return Task.CompletedTask;
    }

    public static string[]? ReadFor(ClaimsPrincipal user, string? identityToken)
    {
        if (identityToken is null || Readable(identityToken) is not { } token || token.Subject != user.FindFirst("sub")?.Value)
        {
            return null;
        }

        return [.. token.Claims.Where(claim => claim.Type == RolesClaimType).Select(claim => claim.Value)];
    }

    private static JsonWebToken? Readable(string identityToken)
    {
        try
        {
            return new JsonWebToken(identityToken);
        }
        catch (Exception exception) when (exception is ArgumentException or SecurityTokenException)
        {
            return null;
        }
    }
}
