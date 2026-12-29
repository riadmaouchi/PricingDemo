using System.Text.Json.Nodes;
using Gateway.Authentication;
using Gateway.IdentityReconciliation;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Time.Testing;

namespace Gateway.Tests.IdentityReconciliation;

public sealed class DeskIdentityReconciliationTests : IDisposable
{
    private const int LongestWaitInSeconds = 600;
    private const string Default = "default-client-scopes";
    private const string Optional = "optional-client-scopes";

    private static readonly Dictionary<string, string?> SharedEnvironment = new()
    {
        ["KEYCLOAK_URL"] = "https://keycloak.test",
        ["KEYCLOAK_ADMIN"] = "platform-admin",
        ["KEYCLOAK_ADMIN_PASSWORD"] = "administrator-password",
        ["REALM"] = "pricing",
        ["GATEWAY_CLIENT_ID"] = "pricing-gateway",
        ["PRICING_ENGINE_CLIENT_ID"] = "pricing-engine",
    };

    private static readonly Dictionary<string, string?> DevelopmentEnvironment = new(SharedEnvironment)
    {
        ["DEVELOPMENT_ACCOUNTS"] = "true",
        ["LOAD_TEST_TRADERS"] = "2",
        ["CLIENT_SITE_CLIENT_ID"] = "pricing-client-site",
        ["CLIENT_SITE_ORIGIN"] = "https://client.test",
        ["CLIENT_SITE_CLIENT_SECRET"] = "client-site-secret",
        ["MARKET_DATA_FEEDER_CLIENT_SECRET"] = "feeder-secret",
        ["QUOTING_BACKTESTER_CLIENT_SECRET"] = "backtester-secret",
        ["TOKEN_LEDGER_CLIENT_SECRET"] = "token-ledger-secret",
        ["DESK_MODEL_CONTEXT_CLIENT_SECRET"] = "model-context-secret",
    };

    private readonly KeycloakInMemory keycloak = ImportedRealm();
    private readonly FakeTimeProvider clock = new();
    private readonly StringWriter log = new();

    [Fact]
    public async Task The_gateway_reads_the_roles_of_the_desk_in_its_identity_token_only()
    {
        await ReconcileAsync(SharedEnvironment);

        keycloak.Names("roles", "name").ShouldBe(["client", "trader"], ignoreOrder: true);
        keycloak.RolesOf["desk-roles"].ShouldBe(["client", "trader"]);
        keycloak.ScopesOfClients[$"pricing-gateway {Default}"].ShouldBe(["basic", "desk-roles"]);
        var scope = keycloak.Entry("client-scopes", "name", "desk-roles").ShouldNotBeNull();
        scope["attributes"]!.ToJsonString().ShouldBe("""{"include.in.token.scope":"false"}""");
        scope["protocolMappers"]![0]!.ToJsonString().ShouldBe(
            """{"name":"desk roles","protocol":"openid-connect","protocolMapper":"oidc-usermodel-realm-role-mapper","config":{"claim.name":"desk_roles","multivalued":"true","jsonType.label":"String","id.token.claim":"true","access.token.claim":"false","userinfo.token.claim":"true"}}""");
    }

    [Fact]
    public async Task The_gateway_may_ask_for_every_api_of_the_cockpit_and_the_engine_for_the_two_it_reads()
    {
        await ReconcileAsync(SharedEnvironment);

        string[] knownToTheRealm = [.. keycloak.Names("client-scopes", "name")];
        GatewayAuthenticationOptions.DefaultScopes.Except(["openid", "profile", "pricing-parameters.write", "instruments.write", "instruments.import"])
            .ShouldBeSubsetOf(knownToTheRealm);
        keycloak.ScopesOfClients[$"pricing-gateway {Optional}"].ShouldBe(
            ["backtests.run", "instruments.read", "market-history.read", "market-news.read", "positions.read", "pricing-parameters.read", "request-history.read", "request-history.read-own", "token-ledger.move", "token-ledger.read", "token-ledger.read-own", "trader-agent.ask"]);
        keycloak.ScopesOfClients[$"pricing-engine {Optional}"].ShouldBe(["market-history.read", "market-news.read", "positions.read"]);
        var positions = keycloak.Entry("client-scopes", "name", "positions.read").ShouldNotBeNull();
        positions["attributes"]!.ToJsonString().ShouldBe("""{"include.in.token.scope":"true","display.on.consent.screen":"false"}""");
        positions["protocolMappers"]!.ToJsonString().ShouldBe(
            """[{"name":"positions-api-audience","protocol":"openid-connect","protocolMapper":"oidc-audience-mapper","config":{"included.custom.audience":"positions-api","access.token.claim":"true","introspection.token.claim":"true"}}]""");
    }

    [Theory]
    [InlineData("desk-model-context", "desk-model-context-audience", "pricing-desk-model-context")]
    [InlineData("quote-requests.trade", "client-api-audience", "pricing-client-api")]
    public async Task A_token_for_a_program_names_its_audience_and_carries_the_roles_of_the_desk(string scope, string mapper, string audience)
    {
        await ReconcileAsync(SharedEnvironment);

        var mappers = keycloak.Entry("client-scopes", "name", scope).ShouldNotBeNull()["protocolMappers"]!.AsArray();
        mappers.Count.ShouldBe(2);
        mappers[0]!["name"]!.GetValue<string>().ShouldBe(mapper);
        mappers[0]!["config"]!["included.custom.audience"]!.GetValue<string>().ShouldBe(audience);
        mappers[1]!["config"]!.ToJsonString().ShouldBe(
            """{"claim.name":"desk_roles","multivalued":"true","jsonType.label":"String","id.token.claim":"false","access.token.claim":"true","userinfo.token.claim":"false"}""");
    }

    [Fact]
    public async Task The_assistant_of_the_desk_is_a_public_client_that_proves_its_sign_in()
    {
        await ReconcileAsync(SharedEnvironment);

        var assistant = keycloak.Entry("clients", "clientId", "desk-assistant").ShouldNotBeNull();
        assistant["publicClient"]!.GetValue<bool>().ShouldBeTrue();
        assistant["standardFlowEnabled"]!.GetValue<bool>().ShouldBeTrue();
        assistant["directAccessGrantsEnabled"]!.GetValue<bool>().ShouldBeFalse();
        assistant["implicitFlowEnabled"]!.GetValue<bool>().ShouldBeFalse();
        assistant["redirectUris"]!.ToJsonString().ShouldBe("""["http://127.0.0.1/*","http://localhost/*"]""");
        assistant["attributes"]!["pkce.code.challenge.method"]!.GetValue<string>().ShouldBe("S256");
        keycloak.ScopesOfClients[$"desk-assistant {Default}"].ShouldBe(["desk-model-context"]);
    }

    [Fact]
    public async Task Each_service_signs_in_with_its_own_secret_and_only_the_scopes_it_needs()
    {
        await ReconcileAsync(DevelopmentEnvironment);

        keycloak.ScopesOfClients[$"market-data-feeder {Default}"].ShouldBe(["instruments.read"]);
        keycloak.ScopesOfClients[$"quoting-backtester {Default}"].ShouldBe(["instruments.read", "market-history.read", "pricing-parameters.read", "request-history.read"]);
        keycloak.ScopesOfClients[$"desk-model-context {Default}"].ShouldBe(["backtests.run"]);
        SecretOf("market-data-feeder").ShouldBe("feeder-secret");
        SecretOf("quoting-backtester").ShouldBe("backtester-secret");
        keycloak.ScopesOfClients[$"token-ledger {Default}"].ShouldBe(["positions.read"]);
        SecretOf("token-ledger").ShouldBe("token-ledger-secret");
        SecretOf("desk-model-context").ShouldBe("model-context-secret");
        var feeder = keycloak.Entry("clients", "clientId", "market-data-feeder").ShouldNotBeNull();
        feeder["serviceAccountsEnabled"]!.GetValue<bool>().ShouldBeTrue();
        foreach (var refused in (string[])["publicClient", "standardFlowEnabled", "directAccessGrantsEnabled", "implicitFlowEnabled"])
        {
            feeder[refused]!.GetValue<bool>().ShouldBeFalse(refused);
        }
    }

    [Fact]
    public async Task The_client_site_is_granted_what_the_gateway_is_but_never_what_belongs_to_the_desk()
    {
        await ReconcileAsync(DevelopmentEnvironment);

        keycloak.ScopesOfClients[$"pricing-client-site {Default}"].ShouldBe(["basic", "desk-roles"]);
        keycloak.ScopesOfClients[$"pricing-client-site {Optional}"].ShouldBe(["instruments.read", "market-history.read", "pricing-parameters.read", "request-history.read-own", "token-ledger.read-own"]);
        var site = keycloak.Entry("clients", "clientId", "pricing-client-site").ShouldNotBeNull();
        site["secret"]!.GetValue<string>().ShouldBe("client-site-secret");
        site["redirectUris"]!.ToJsonString().ShouldBe("""["https://client.test/signin-oidc"]""");
        site["webOrigins"]!.ToJsonString().ShouldBe("""["https://client.test"]""");
        site["attributes"]!["post.logout.redirect.uris"]!.GetValue<string>().ShouldBe("https://client.test/*");
        site["attributes"]!["pkce.code.challenge.method"]!.GetValue<string>().ShouldBe("S256");
        site["standardFlowEnabled"]!.GetValue<bool>().ShouldBeTrue();
        foreach (var refused in (string[])["publicClient", "serviceAccountsEnabled", "directAccessGrantsEnabled", "implicitFlowEnabled"])
        {
            site[refused]!.GetValue<bool>().ShouldBeFalse(refused);
        }
    }

    [Fact]
    public async Task Development_accounts_hold_their_roles_and_the_client_changes_its_password_at_the_first_sign_in()
    {
        keycloak.Add("users", new JsonObject { ["username"] = "trader" });

        await ReconcileAsync(DevelopmentEnvironment);

        keycloak.RolesOf["trader"].ShouldBe(["client", "trader"]);
        keycloak.RolesOf["client"].ShouldBe(["client"]);
        keycloak.RolesOf["trader-webkit"].ShouldBe(["client", "trader"]);
        keycloak.Entry("users", "username", "client").ShouldNotBeNull()["credentials"]!.ToJsonString().ShouldBe("""[{"type":"password","value":"client","temporary":true}]""");
        var webkit = keycloak.Entry("users", "username", "trader-webkit").ShouldNotBeNull();
        webkit["credentials"]!.ToJsonString().ShouldBe("""[{"type":"password","value":"trader-webkit","temporary":false}]""");
        webkit["enabled"]!.GetValue<bool>().ShouldBeTrue();
        webkit["emailVerified"]!.GetValue<bool>().ShouldBeTrue();
        webkit["email"]!.GetValue<string>().ShouldBe("trader-webkit@pricing.local");
        webkit["firstName"]!.GetValue<string>().ShouldBe("Webkit");
        webkit["lastName"]!.GetValue<string>().ShouldBe("Trader");
    }

    [Fact]
    public async Task Load_test_traders_are_imported_at_once_and_existing_ones_are_left_alone()
    {
        await ReconcileAsync(DevelopmentEnvironment);

        var import = keycloak.ImportedAccounts.ShouldNotBeNull();
        import["ifResourceExists"]!.GetValue<string>().ShouldBe("SKIP");
        import["users"]!.AsArray().Select(user => user!["username"]!.GetValue<string>()).ShouldBe(["load-trader-001", "load-trader-002"]);
        import["users"]![1]!["realmRoles"]!.ToJsonString().ShouldBe("""["client","trader"]""");
        import["users"]![1]!["lastName"]!.GetValue<string>().ShouldBe("Trader 2");
        log.ToString().ShouldContain("2 load test traders reconciled");
    }

    [Fact]
    public async Task A_shared_environment_gets_no_account_no_client_site_and_no_service_it_did_not_ask_for()
    {
        await ReconcileAsync(SharedEnvironment);

        keycloak.Names("users", "username").ShouldBeEmpty();
        keycloak.ImportedAccounts.ShouldBeNull();
        keycloak.Names("clients", "clientId").ShouldBe(["pricing-gateway", "pricing-engine", "desk-assistant"], ignoreOrder: true);
    }

    [Fact]
    public async Task Running_again_creates_nothing_twice_and_keeps_what_an_operator_added()
    {
        await ReconcileAsync(DevelopmentEnvironment);
        keycloak.Entry("clients", "clientId", "pricing-client-site").ShouldNotBeNull()["description"] = "kept";
        keycloak.Changes.Clear();

        await ReconcileAsync(new Dictionary<string, string?>(DevelopmentEnvironment) { ["CLIENT_SITE_CLIENT_SECRET"] = "rotated-secret" });

        keycloak.Changes.ShouldNotContain(change => change == "POST roles" || change == "POST client-scopes" || change == "POST clients" || change == "POST users");
        SecretOf("pricing-client-site").ShouldBe("rotated-secret");
        keycloak.Entry("clients", "clientId", "pricing-client-site").ShouldNotBeNull()["description"]!.GetValue<string>().ShouldBe("kept");
    }

    [Fact]
    public async Task It_waits_for_keycloak_to_answer_then_for_the_realm_to_be_imported()
    {
        keycloak.AnswersBeforeItIsUp = 3;
        keycloak.ReadingsBeforeTheRealmIsImported = 2;

        await ReconcileAsync(SharedEnvironment);

        log.ToString().ShouldEndWith($"desk identity reconciled in realm pricing{Environment.NewLine}");
        (clock.GetUtcNow() - clock.Start).ShouldBeGreaterThanOrEqualTo(TimeSpan.FromSeconds(5));
    }

    [Theory]
    [InlineData(int.MaxValue, 0, "503")]
    [InlineData(0, int.MaxValue, "the realm pricing does not exist")]
    public async Task It_gives_up_after_five_minutes_and_says_what_was_missing(int answersBeforeItIsUp, int readingsBeforeTheImport, string reason)
    {
        keycloak.AnswersBeforeItIsUp = answersBeforeItIsUp;
        keycloak.ReadingsBeforeTheRealmIsImported = readingsBeforeTheImport;

        var failure = await Should.ThrowAsync<TimeoutException>(ReconcileAsync(SharedEnvironment));

        failure.Message.ShouldContain("after 5 minutes");
        failure.Message.ShouldContain(reason);
        keycloak.Changes.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_administrator_signs_in_once_and_again_before_the_token_runs_out()
    {
        await ReconcileAsync(DevelopmentEnvironment);
        keycloak.SignIns.ShouldBe(1);
        keycloak.UserAgents.ShouldContain("pricing-platform");

        using var session = new KeycloakAdministratorSession(DeskIdentitySettings.Of(Configured(SharedEnvironment)), clock, keycloak);
        using var administration = new HttpClient(session, disposeHandler: false);
        administration.BaseAddress = new Uri("https://keycloak.test");
        var realm = new KeycloakRealm(administration, "pricing");
        (await realm.IsImportedAsync(TestContext.Current.CancellationToken)).ShouldBeTrue();
        clock.Advance(TimeSpan.FromSeconds(29));
        await realm.IsImportedAsync(TestContext.Current.CancellationToken);
        keycloak.SignIns.ShouldBe(2);
        clock.Advance(TimeSpan.FromSeconds(1));
        await realm.IsImportedAsync(TestContext.Current.CancellationToken);
        keycloak.SignIns.ShouldBe(3);
    }

    [Fact]
    public async Task A_change_keycloak_refuses_stops_the_reconciliation_and_says_which()
    {
        using var session = new KeycloakAdministratorSession(DeskIdentitySettings.Of(Configured(SharedEnvironment)), clock, keycloak);
        using var administration = new HttpClient(session, disposeHandler: false);
        administration.BaseAddress = new Uri("https://keycloak.test");

        var failure = await Should.ThrowAsync<HttpRequestException>(
            new KeycloakRealm(administration, "pricing").PostAsync("/unknown", new JsonObject(), TestContext.Current.CancellationToken));

        failure.Message.ShouldBe("""Keycloak answered 400 to POST /unknown: {"error":"unknown request"}""");
    }

    [Theory]
    [InlineData("KEYCLOAK_URL")]
    [InlineData("KEYCLOAK_ADMIN_PASSWORD")]
    [InlineData("REALM")]
    public void A_missing_setting_is_named(string variable) =>
        Should.Throw<InvalidOperationException>(() => DeskIdentitySettings.Of(Configured(new Dictionary<string, string?>(SharedEnvironment) { [variable] = "" })))
            .Message.ShouldBe($"{variable} is not set.");

    [Fact]
    public void The_gateway_reconciles_instead_of_serving_only_when_asked()
    {
        DeskIdentityReconciliationCommand.IsRequested(["--reconcile-desk-identity"]).ShouldBeTrue();
        DeskIdentityReconciliationCommand.IsRequested([]).ShouldBeFalse();
    }

    public void Dispose()
    {
        keycloak.Dispose();
        log.Dispose();
    }

    private static KeycloakInMemory ImportedRealm()
    {
        var realm = new KeycloakInMemory();
        realm.Add("clients", new JsonObject { ["clientId"] = "pricing-gateway" });
        realm.Add("clients", new JsonObject { ["clientId"] = "pricing-engine" });
        foreach (var scope in (string[])["basic", "instruments.read", "pricing-parameters.read"])
        {
            realm.Add("client-scopes", new JsonObject { ["name"] = scope });
        }

        realm.Assign("pricing-gateway", Default, "basic");
        realm.Assign("pricing-gateway", Optional, "instruments.read");
        realm.Assign("pricing-gateway", Optional, "pricing-parameters.read");
        return realm;
    }

    private static IConfiguration Configured(Dictionary<string, string?> environment) => new ConfigurationBuilder().AddInMemoryCollection(environment).Build();

    private string? SecretOf(string clientId) => keycloak.Entry("clients", "clientId", clientId)?["secret"]?.GetValue<string>();

    private async Task ReconcileAsync(Dictionary<string, string?> environment)
    {
        var reconciliation = DeskIdentityReconciliationCommand.RunAsync(DeskIdentitySettings.Of(Configured(environment)), keycloak, clock, log, TestContext.Current.CancellationToken);
        for (var seconds = 0; seconds < LongestWaitInSeconds && !reconciliation.IsCompleted; seconds++)
        {
            clock.Advance(TimeSpan.FromSeconds(1));
            await Task.Yield();
        }

        reconciliation.IsCompleted.ShouldBeTrue("the reconciliation still waits after its limit");
        await reconciliation;
    }
}
