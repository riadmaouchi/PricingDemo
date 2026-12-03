using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Builder;

namespace HttpApiConventions;

public static class ScopeAuthorization
{
    public const string ScopeClaimType = "scope";

    public static string PolicyNameFor(ApiScope scope) => $"scope:{scope.Name}";

    public static AuthorizationPolicy BuildPolicyRequiring(ApiScope scope) =>
        new AuthorizationPolicyBuilder()
            .RequireAuthenticatedUser()
            .RequireAssertion(context => HasScope(context.User, scope.Name))
            .Build();

    public static bool HasScope(ClaimsPrincipal user, string scopeName) =>
        user.FindAll(ScopeClaimType)
            .SelectMany(claim => claim.Value.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .Contains(scopeName, StringComparer.Ordinal);

    public static TBuilder RequireScope<TBuilder>(this TBuilder endpoint, ApiScope scope)
        where TBuilder : IEndpointConventionBuilder =>
        endpoint.RequireAuthorization(PolicyNameFor(scope)).WithMetadata(new RequiredScopeMetadata(scope));
}
