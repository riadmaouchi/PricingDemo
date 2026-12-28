using Gateway.Authentication;

namespace Gateway.Tests;

public sealed class GatewayAuthenticationOptionsTests
{
    [Fact]
    public void A_gateway_without_settings_signs_in_on_the_local_realm_with_https_metadata_and_every_desk_scope()
    {
        var options = new GatewayAuthenticationOptions();

        (options.Authority, options.ClientId, options.ClientSecret, options.RequireHttpsMetadata)
            .ShouldBe(("http://localhost:8080/realms/pricing", "pricing-gateway", string.Empty, true));
        options.EffectiveScopes.ShouldBe([
            "openid", "profile",
            "instruments.read", "instruments.write", "instruments.import",
            "pricing-parameters.read", "pricing-parameters.write",
            "positions.read",
            "request-history.read", "request-history.read-own",
            "market-history.read",
            "trader-agent.ask",
            "market-news.read",
            "backtests.run",
        ]);
    }

    [Fact]
    public void The_development_realm_grants_every_scope_the_cockpit_asks_for_at_sign_in() =>
        ScopesMissingFrom(DevelopmentRealm).ShouldBeEmpty();

    [Fact]
    public void The_realm_of_the_chart_grants_every_scope_but_the_one_the_reconciliation_creates()
    {
        ScopesMissingFrom(ChartRealm).ShouldBe(["request-history.read-own"]);
        Reconciliation.ShouldContain(" request-history.read-own:request-history-api");
        Reconciliation.ShouldContain(" market-history.read:market-history-recorder");
        Reconciliation.ShouldContain(" trader-agent.ask:trader-agent-api");
        Reconciliation.ShouldContain(" market-news.read:market-news-api");
        Reconciliation.ShouldContain(" backtests.run:quoting-backtester");
    }

    private static string DevelopmentRealm => File.ReadAllText(Path.Combine(Repository.FullName, "deploy", "keycloak", "pricing-realm.json"));

    private static string ChartRealm => File.ReadAllText(Path.Combine(Repository.FullName, "deploy", "helm", "pricing-platform", "files", "pricing-realm.json.tpl"));

    private static string Reconciliation => File.ReadAllText(Path.Combine(Repository.FullName, "deploy", "keycloak", "reconcile-desk-roles.sh"));

    private static DirectoryInfo Repository
    {
        get
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);
            while (!File.Exists(Path.Combine(directory.FullName, "PricingDemo.slnx")))
            {
                directory = directory.Parent.ShouldNotBeNull();
            }

            return directory;
        }
    }

    private static string[] ScopesMissingFrom(string realm) =>
        [.. GatewayAuthenticationOptions.DefaultScopes.Except(["openid", "profile"]).Where(scope => !realm.Contains($"\"{scope}\"", StringComparison.Ordinal))];

    [Fact]
    public void Scopes_set_for_an_environment_replace_the_defaults()
    {
        var options = new GatewayAuthenticationOptions { Scopes = ["openid", "instruments.read"] };

        options.EffectiveScopes.ShouldBe(["openid", "instruments.read"]);
    }

    [Fact]
    public void The_client_site_asks_only_for_the_scopes_its_keycloak_client_is_granted()
    {
        var options = new GatewayAuthenticationOptions();

        options.ScopesFor(GatewayAudience.Client).ShouldBe(["openid", "profile", "instruments.read", "pricing-parameters.read", "request-history.read-own"]);
        options.ScopesFor(GatewayAudience.Client).ShouldNotContain("positions.read");
        options.ScopesFor(GatewayAudience.Client).ShouldNotContain("market-history.read");
        options.ScopesFor(GatewayAudience.Cockpit).ShouldBe(options.EffectiveScopes);
        new GatewayAuthenticationOptions { Scopes = ["openid"] }.ScopesFor(GatewayAudience.Client).ShouldBe(["openid"]);
    }

    [Fact]
    public void Scopes_carry_the_prefix_of_their_api_and_ask_for_the_refresh_token_the_roles_are_read_with()
    {
        var options = new GatewayAuthenticationOptions { ApiScopePrefix = "api://pricing/", DeskRolesFrom = DeskRolesSource.IdentityToken };

        options.ScopesFor(GatewayAudience.Client).ShouldBe([
            "openid", "profile",
            "api://pricing/instruments.read", "api://pricing/pricing-parameters.read", "api://pricing/request-history.read-own",
            "offline_access",
        ]);
    }

    [Fact]
    public void A_cockpit_session_never_signs_in_on_the_client_site_sharing_its_host()
    {
        BackendForFrontendAuthentication.SessionCookieNameOf(GatewayAudience.Client).ShouldBe("__Host-pricing-client-session");
        BackendForFrontendAuthentication.SessionCookieNameOf(GatewayAudience.Cockpit).ShouldBe("__Host-pricing-session");
    }
}
