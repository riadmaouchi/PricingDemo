using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;

namespace HttpApiConventions;

public static class ScopeAuthorization
{
    public const string ScopeClaimType = "scope";
    public const string EntraScopeClaimType = "scp";
    public const string EntraApplicationRoleClaimType = "roles";

    public static string PolicyNameFor(ApiScope scope) => $"scope:{scope.Name}";

    public static AuthorizationPolicy BuildPolicyRequiring(ApiScope scope) =>
        new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .RequireAssertion(context => HasScope(context.User, scope.Name))
            .Build();

    public static bool HasScope(ClaimsPrincipal user, string scopeName) =>
        GrantedScopes(user).Contains(scopeName, StringComparer.Ordinal);

    private static IEnumerable<string> GrantedScopes(ClaimsPrincipal user)
    {
        var delegated = user.FindAll(claim => claim.Type is ScopeClaimType or EntraScopeClaimType).ToArray();
        return delegated.Length > 0
            ? delegated.SelectMany(claim => claim.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            : user.FindAll(EntraApplicationRoleClaimType).Select(claim => claim.Value);
    }

    public static TBuilder RequireScope<TBuilder>(this TBuilder endpoint, ApiScope scope)
        where TBuilder : IEndpointConventionBuilder =>
        endpoint.RequireAuthorization(PolicyNameFor(scope)).WithMetadata(new RequiredScopeMetadata(scope));
}
