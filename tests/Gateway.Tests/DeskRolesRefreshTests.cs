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
        tokens["expires_at"].ShouldBe(Now.AddMinutes(5).ToString("o", System.Globalization.CultureInfo.InvariantCulture));
    }

    [Fact]
    public void A_token_response_without_access_token_renews_nothing()
    {
        using var response = JsonDocument.Parse("""{"error":"invalid_grant"}""");

        DeskRolesRefresh.TokensOf(response.RootElement, Now).ShouldBeNull();
    }

    private static Claim InstantClaim(string type, DateTimeOffset instant) => new(type, instant.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture));

    [Theory]
    [InlineData(System.Net.HttpStatusCode.OK, DeskRolesRefresh.RolesCheck.Read)]
    [InlineData(System.Net.HttpStatusCode.BadRequest, DeskRolesRefresh.RolesCheck.Refused)]
    [InlineData(System.Net.HttpStatusCode.Unauthorized, DeskRolesRefresh.RolesCheck.Refused)]
    [InlineData(System.Net.HttpStatusCode.Forbidden, DeskRolesRefresh.RolesCheck.Refused)]
    [InlineData(System.Net.HttpStatusCode.ServiceUnavailable, DeskRolesRefresh.RolesCheck.Unreachable)]
    [InlineData(System.Net.HttpStatusCode.TooManyRequests, DeskRolesRefresh.RolesCheck.Unreachable)]
    [InlineData(System.Net.HttpStatusCode.NoContent, DeskRolesRefresh.RolesCheck.Read)]
    [InlineData((System.Net.HttpStatusCode)299, DeskRolesRefresh.RolesCheck.Read)]
    [InlineData(System.Net.HttpStatusCode.MultipleChoices, DeskRolesRefresh.RolesCheck.Unreachable)]
    public void Keycloak_answers_are_read_as_roles_a_definitive_refusal_or_an_outage(System.Net.HttpStatusCode status, DeskRolesRefresh.RolesCheck check) =>
        DeskRolesRefresh.CheckOf(status).ShouldBe(check);

    [Theory]
    [InlineData(DeskRolesRefresh.RolesCheck.Read, null, DeskRolesRefresh.RolesCheck.Read)]
    [InlineData(DeskRolesRefresh.RolesCheck.Refused, DeskRolesRefresh.RolesCheck.Refused, DeskRolesRefresh.RolesCheck.Refused)]
    [InlineData(DeskRolesRefresh.RolesCheck.Refused, DeskRolesRefresh.RolesCheck.Unreachable, DeskRolesRefresh.RolesCheck.Unreachable)]
    [InlineData(DeskRolesRefresh.RolesCheck.Unreachable, DeskRolesRefresh.RolesCheck.Refused, DeskRolesRefresh.RolesCheck.Refused)]
    [InlineData(DeskRolesRefresh.RolesCheck.Unreachable, DeskRolesRefresh.RolesCheck.Read, DeskRolesRefresh.RolesCheck.Unreachable)]
    [InlineData(DeskRolesRefresh.RolesCheck.Refused, null, DeskRolesRefresh.RolesCheck.Refused)]
    [InlineData(DeskRolesRefresh.RolesCheck.Unreachable, null, DeskRolesRefresh.RolesCheck.Unreachable)]
    public void A_session_is_revoked_only_when_keycloak_refuses_to_renew_its_tokens(DeskRolesRefresh.RolesCheck userInfo, DeskRolesRefresh.RolesCheck? tokenRefresh, DeskRolesRefresh.RolesCheck concluded) =>
        DeskRolesRefresh.Concluded(userInfo, tokenRefresh).ShouldBe(concluded);

    [Theory]
    [InlineData(29, true)]
    [InlineData(30, false)]
    public void Roles_already_read_are_kept_through_a_short_keycloak_outage_only(int minutesSinceLastRead, bool kept) =>
        DeskRolesRefresh.KeepsStaleRoles(SessionWith(new Claim(DeskRoles.ClaimType, "trader"), InstantClaim(DeskRolesRefresh.CheckedAtClaimType, Now.AddMinutes(-minutesSinceLastRead))), Now).ShouldBe(kept);

    [Fact]
    public void A_session_without_roles_never_survives_an_outage() =>
        DeskRolesRefresh.KeepsStaleRoles(SessionWith(InstantClaim(DeskRolesRefresh.CheckedAtClaimType, Now)), Now).ShouldBeFalse();

    [Theory]
    [InlineData(11 * 60 + 59, false)]
    [InlineData(12 * 60, true)]
    public void A_session_ends_twelve_hours_after_sign_in_however_active_it_is(int minutesSinceSignIn, bool ended) =>
        DeskRolesRefresh.IsPastSessionLifetime(SessionWith(InstantClaim(DeskRolesRefresh.SessionStartedAtClaimType, Now.AddMinutes(-minutesSinceSignIn))), Now).ShouldBe(ended);

    [Fact]
    public void The_start_of_a_session_is_recorded_once_and_kept_through_role_refreshes()
    {
        var started = DeskRolesRefresh.StartingSession(SessionWith(), Now);
        var later = DeskRolesRefresh.StartingSession(DeskRolesRefresh.WithDeskRoles(started, ["trader"], Now.AddHours(3)), Now.AddHours(3));

        DeskRolesRefresh.SessionStartOf(later).ShouldBe(Now);
        DeskRolesRefresh.SessionEndOf(later).ShouldBe(Now.AddHours(12));
        DeskRolesRefresh.IsPastSessionLifetime(SessionWith(), Now).ShouldBeFalse();
    }

    [Fact]
    public void A_principal_with_its_roles_read_again_keeps_its_display_name()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity([new Claim("sub", "ada"), new Claim("name", "Ada Lovelace"), new Claim(DeskRoles.ClaimType, "client")], "cookie"));

        var refreshed = DeskRolesRefresh.WithDeskRoles(user, ["trader", "trader"], Now);

        refreshed.Identity!.Name.ShouldBe("Ada Lovelace");
        refreshed.IsInRole("trader").ShouldBeTrue();
        refreshed.FindAll(DeskRoles.ClaimType).Select(claim => claim.Value).ShouldBe(["trader"]);
    }
}
