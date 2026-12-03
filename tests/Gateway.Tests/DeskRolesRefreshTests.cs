using System.Security.Claims;
using System.Text.Json;
using Gateway.Authentication;

namespace Gateway.Tests;

public sealed class DeskRolesRefreshTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 12, 0, 0, TimeSpan.Zero);

    private static ClaimsPrincipal SessionWith(params Claim[] claims) => new(new ClaimsIdentity([new Claim("sub", "ada"), .. claims], "cookie"));

    [Fact]
    public void A_session_whose_roles_were_never_read_from_keycloak_is_refreshed_at_once() =>
        DeskRolesRefresh.IsDue(SessionWith(new Claim(DeskRoles.ClaimType, "client")), Now).ShouldBeTrue();

    [Theory]
    [InlineData(299, false)]
    [InlineData(300, true)]
    public void Roles_are_read_again_every_five_minutes(int secondsSinceLastRead, bool isDue) =>
        DeskRolesRefresh.IsDue(SessionWith(new Claim(DeskRolesRefresh.CheckedAtClaimType, Now.AddSeconds(-secondsSinceLastRead).ToUnixTimeSeconds().ToString())), Now)
            .ShouldBe(isDue);

    [Fact]
    public void Refreshed_roles_replace_the_previous_ones_and_keep_every_other_claim()
    {
        var session = SessionWith(new Claim("name", "Ada Trader"), new Claim(DeskRoles.ClaimType, "client"), new Claim(DeskRolesRefresh.CheckedAtClaimType, "1"));

        var refreshed = DeskRolesRefresh.WithDeskRoles(session, ["client", "trader", "trader"], Now);

        refreshed.FindAll(DeskRoles.ClaimType).Select(claim => claim.Value).ShouldBe(["client", "trader"]);
        refreshed.FindFirst(DeskRolesRefresh.CheckedAtClaimType)!.Value.ShouldBe(Now.ToUnixTimeSeconds().ToString());
        refreshed.FindFirst("sub")!.Value.ShouldBe("ada");
        refreshed.FindFirst("name")!.Value.ShouldBe("Ada Trader");
        refreshed.Identity!.IsAuthenticated.ShouldBeTrue();
        refreshed.Identity.AuthenticationType.ShouldBe("cookie");
    }

    [Fact]
    public void A_role_removed_in_keycloak_disappears_from_the_session() =>
        DeskRolesRefresh.WithDeskRoles(SessionWith(new Claim(DeskRoles.ClaimType, "trader")), [], Now).FindAll(DeskRoles.ClaimType).ShouldBeEmpty();

    [Theory]
    [InlineData("""{"sub":"ada","desk_roles":["client","trader"]}""", new[] { "client", "trader" })]
    [InlineData("""{"sub":"ada"}""", new string[0])]
    [InlineData("""{"sub":"ada","desk_roles":"trader"}""", new string[0])]
    [InlineData("""{"sub":"ada","desk_roles":["client",3]}""", new[] { "client" })]
    public void Roles_are_read_from_the_user_information_keycloak_returns(string userInfo, string[] roles)
    {
        using var document = JsonDocument.Parse(userInfo);

        DeskRolesRefresh.DeskRolesOf(document.RootElement).ShouldBe(roles);
    }

    [Fact]
    public void A_session_without_any_desk_role_signs_in_again_when_its_roles_cannot_be_read()
    {
        DeskRolesRefresh.ShouldSignInAgain(SessionWith()).ShouldBeTrue();
        DeskRolesRefresh.ShouldSignInAgain(SessionWith(new Claim(DeskRoles.ClaimType, "client"))).ShouldBeFalse();
    }

    [Fact]
    public void Renewed_tokens_are_kept_with_their_expiry()
    {
        using var response = JsonDocument.Parse("""{"access_token":"access","refresh_token":"refresh","id_token":"identity","expires_in":300}""");

        var tokens = DeskRolesRefresh.TokensOf(response.RootElement, Now)!.ToDictionary(token => token.Name, token => token.Value);

        tokens["access_token"].ShouldBe("access");
        tokens["refresh_token"].ShouldBe("refresh");
        tokens["id_token"].ShouldBe("identity");
        tokens["token_type"].ShouldBe("Bearer");
        DateTimeOffset.Parse(tokens["expires_at"], System.Globalization.CultureInfo.InvariantCulture).ShouldBe(Now.AddMinutes(5));
    }

    [Fact]
    public void A_token_response_without_access_token_renews_nothing()
    {
        using var response = JsonDocument.Parse("""{"error":"invalid_grant"}""");

        DeskRolesRefresh.TokensOf(response.RootElement, Now).ShouldBeNull();
    }
}
