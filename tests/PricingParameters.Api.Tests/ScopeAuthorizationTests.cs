using System.Security.Claims;
using HttpApiConventions;

namespace PricingParameters.Api.Tests;

public sealed class ScopeAuthorizationTests
{
    private static ClaimsPrincipal CallerWith(params (string Type, string Value)[] claims) =>
        new(new ClaimsIdentity(claims.Select(claim => new Claim(claim.Type, claim.Value)), "test"));

    [Theory]
    [InlineData("scope")]
    [InlineData("scp")]
    public void A_user_token_grants_each_scope_it_lists_whoever_issued_it(string claimType)
    {
        var caller = CallerWith((claimType, "instruments.read positions.read"));

        ScopeAuthorization.HasScope(caller, "positions.read").ShouldBeTrue();
        ScopeAuthorization.HasScope(caller, "positions").ShouldBeFalse();
    }

    [Fact]
    public void A_service_token_without_scopes_grants_the_roles_of_its_application()
    {
        var service = CallerWith(("roles", "instruments.read"), ("roles", "market-history.read"));

        ScopeAuthorization.HasScope(service, "market-history.read").ShouldBeTrue();
        ScopeAuthorization.HasScope(service, "positions.read").ShouldBeFalse();
    }

    [Theory]
    [InlineData("scope")]
    [InlineData("scp")]
    public void The_roles_of_a_user_never_widen_the_scopes_of_the_token(string claimType)
    {
        var user = CallerWith((claimType, "instruments.read"), ("roles", "positions.read"));

        ScopeAuthorization.HasScope(user, "positions.read").ShouldBeFalse();
    }
}
