using System.Security.Claims;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace HttpApiConventions;

public static class ClientDirectoryAuthentication
{
    public const string BearerScheme = "ClientDirectoryBearer";
    private const string BearerPrefix = "Bearer ";

    public static void AddClientDirectory(this AuthenticationBuilder authentication, ClientDirectoryOptions directory, bool requireHttpsMetadata, IReadOnlyList<ApiScope> scopes)
    {
        directory.RefuseAnIncompleteDeclaration();
        var scopesOpenToClients = scopes.Where(scope => scope.IsOpenToClients).Select(scope => scope.Name).ToHashSet(StringComparer.Ordinal);
        authentication.AddJwtBearer(BearerScheme, options =>
        {
            options.Authority = directory.Authority;
            options.Audience = directory.Audience;
            options.RequireHttpsMetadata = requireHttpsMetadata;
            options.MapInboundClaims = false;
            options.TokenValidationParameters.ValidIssuer = directory.Issuer;
            options.TokenValidationParameters.ClockSkew = TimeSpan.FromSeconds(30);
            options.Events = new JwtBearerEvents
            {
                OnTokenValidated = context =>
                {
                    context.Principal = LimitedToTheScopesOpenToClients(context.Principal!, scopesOpenToClients);
                    return Task.CompletedTask;
                },
            };
        });
    }

    public static string? SchemeFor(HttpContext context, ClientDirectoryOptions directory) =>
        IssuerOf(context.Request.Headers.Authorization.ToString()) == directory.Issuer ? BearerScheme : null;

    public static ClaimsPrincipal LimitedToTheScopesOpenToClients(ClaimsPrincipal client, IReadOnlySet<string> scopesOpenToClients)
    {
        var granted = ScopeAuthorization.DelegatedScopes(client).Where(scopesOpenToClients.Contains);
        var claims = client.Claims.Where(claim => !ScopeAuthorization.GrantsScopes(claim)).Append(new Claim(ScopeAuthorization.ScopeClaimType, string.Join(' ', granted)));
        return new ClaimsPrincipal(new ClaimsIdentity(claims, client.Identity?.AuthenticationType));
    }

    private static string? IssuerOf(string authorization)
    {
        if (!authorization.StartsWith(BearerPrefix, StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        try
        {
            return new JsonWebToken(authorization[BearerPrefix.Length..].Trim()).Issuer;
        }
        catch (Exception exception) when (exception is ArgumentException or SecurityTokenException)
        {
            return null;
        }
    }
}
