using System.Globalization;
using System.Text.Json.Nodes;
using Gateway.Authentication;

namespace Gateway.IdentityReconciliation;

public sealed class DeskIdentityReconciliation(DeskIdentitySettings settings, KeycloakRealm realm, TimeProvider clock, TextWriter log)
{
    public static readonly TimeSpan LongestWaitForTheRealm = TimeSpan.FromMinutes(5);

    private static readonly TimeSpan PauseBetweenAttempts = TimeSpan.FromSeconds(1);

    private readonly Dictionary<string, string> scopes = new(StringComparer.Ordinal);

    public async Task RunAsync(CancellationToken cancellationToken)
    {
        await WaitForTheRealmAsync(cancellationToken);
        await ReconcileRolesAsync(cancellationToken);
        foreach (var (scope, identifier) in await realm.ClientScopesAsync(cancellationToken))
        {
            scopes[scope] = identifier;
        }

        var gateway = await GatewayAsync(cancellationToken);
        await ReconcileTheScopesOfTheGatewayAsync(gateway, cancellationToken);
        await ReconcileTheDeskAssistantAsync(cancellationToken);
        await ScopeAsync(DeskIdentityScopes.OfTheClientApi(), cancellationToken);
        foreach (var service in settings.Services)
        {
            await ReconcileServiceAsync(service, cancellationToken);
        }

        if (settings.ClientSite is { } clientSite)
        {
            await ReconcileTheClientSiteAsync(clientSite, gateway, cancellationToken);
        }

        if (settings.HoldsDevelopmentAccounts)
        {
            await ReconcileDevelopmentAccountsAsync(cancellationToken);
        }

        await TellAsync($"desk identity reconciled in realm {settings.Realm}", cancellationToken);
    }

    private async Task WaitForTheRealmAsync(CancellationToken cancellationToken)
    {
        var startedAt = clock.GetTimestamp();
        string? lastFailure = null;
        while (clock.GetElapsedTime(startedAt) < LongestWaitForTheRealm)
        {
            try
            {
                if (await realm.IsImportedAsync(cancellationToken))
                {
                    return;
                }

                lastFailure = $"the realm {settings.Realm} does not exist";
            }
            catch (HttpRequestException failure)
            {
                lastFailure = failure.Message;
            }

            await Task.Delay(PauseBetweenAttempts, clock, cancellationToken);
        }

        throw new TimeoutException($"Keycloak at {settings.KeycloakUrl} did not serve the realm {settings.Realm} after {LongestWaitForTheRealm.TotalMinutes} minutes: {lastFailure}.");
    }

    private async Task ReconcileRolesAsync(CancellationToken cancellationToken)
    {
        foreach (var role in (string[])[DeskRoles.Client, DeskRoles.Trader])
        {
            if (await realm.FindRoleAsync(role, cancellationToken) is null)
            {
                await realm.PostAsync("/roles", new JsonObject { ["name"] = role, ["description"] = $"Desk {role}" }, cancellationToken);
                await TellAsync($"role {role} created", cancellationToken);
            }
        }
    }

    private async Task<string> GatewayAsync(CancellationToken cancellationToken) =>
        KeycloakRealm.IdentifierOf(await realm.FindClientAsync(settings.GatewayClientId, cancellationToken)
            ?? throw new InvalidOperationException($"The realm {settings.Realm} has no client {settings.GatewayClientId}."));

    private async Task ReconcileTheScopesOfTheGatewayAsync(string gateway, CancellationToken cancellationToken)
    {
        var deskRoles = await ScopeAsync(DeskIdentityScopes.DeskRolesOfTheIdentityToken(), cancellationToken);
        await realm.PostAsync($"/client-scopes/{deskRoles}/scope-mappings/realm", await RolesAsync([DeskRoles.Client, DeskRoles.Trader], cancellationToken), cancellationToken);
        await realm.AssignScopeAsync(gateway, ScopeAssignment.Default, deskRoles, cancellationToken);

        var pricingEngine = await realm.FindClientAsync(settings.PricingEngineClientId, cancellationToken);
        foreach (var access in DeskIdentityScopes.OfTheGateway)
        {
            var scope = await ScopeAsync(DeskIdentityScopes.Of(access), cancellationToken);
            await realm.AssignScopeAsync(gateway, ScopeAssignment.Optional, scope, cancellationToken);
            if (pricingEngine is not null && access.IsGrantedToThePricingEngine)
            {
                await realm.AssignScopeAsync(KeycloakRealm.IdentifierOf(pricingEngine), ScopeAssignment.Optional, scope, cancellationToken);
            }
        }
    }

    private async Task ReconcileTheDeskAssistantAsync(CancellationToken cancellationToken)
    {
        var modelContext = await ScopeAsync(DeskIdentityScopes.OfTheDeskModelContext(), cancellationToken);
        var assistant = await ClientAsync(
            new JsonObject
            {
                ["clientId"] = "desk-assistant",
                ["name"] = "Desk assistant (model context clients)",
                ["publicClient"] = true,
                ["standardFlowEnabled"] = true,
                ["directAccessGrantsEnabled"] = false,
                ["implicitFlowEnabled"] = false,
                ["redirectUris"] = new JsonArray("http://127.0.0.1/*", "http://localhost/*"),
                ["attributes"] = new JsonObject { ["pkce.code.challenge.method"] = "S256" },
            },
            cancellationToken);
        await realm.AssignScopeAsync(assistant, ScopeAssignment.Default, modelContext, cancellationToken);
    }

    private async Task ReconcileServiceAsync(ServiceIdentity service, CancellationToken cancellationToken)
    {
        var client = await ClientAsync(
            new JsonObject
            {
                ["clientId"] = service.ClientId,
                ["name"] = service.Name,
                ["publicClient"] = false,
                ["serviceAccountsEnabled"] = true,
                ["standardFlowEnabled"] = false,
                ["directAccessGrantsEnabled"] = false,
                ["implicitFlowEnabled"] = false,
            },
            cancellationToken);
        await ReviseClientAsync(service.ClientId, representation => representation["secret"] = service.Secret, cancellationToken);
        foreach (var granted in service.GrantedScopes)
        {
            if (scopes.TryGetValue(granted, out var scope))
            {
                await realm.AssignScopeAsync(client, ScopeAssignment.Default, scope, cancellationToken);
            }
        }
    }

    private async Task ReconcileTheClientSiteAsync(ClientSiteIdentity site, string gateway, CancellationToken cancellationToken)
    {
        var client = await ClientAsync(
            new JsonObject
            {
                ["clientId"] = site.ClientId,
                ["name"] = "Client site",
                ["publicClient"] = false,
                ["standardFlowEnabled"] = true,
                ["directAccessGrantsEnabled"] = false,
                ["implicitFlowEnabled"] = false,
                ["serviceAccountsEnabled"] = false,
            },
            cancellationToken);
        await ReviseClientAsync(
            site.ClientId,
            representation =>
            {
                representation["secret"] = site.Secret;
                representation["redirectUris"] = new JsonArray($"{site.Origin}/signin-oidc");
                representation["webOrigins"] = new JsonArray(site.Origin);
                var attributes = representation["attributes"] as JsonObject ?? [];
                attributes["post.logout.redirect.uris"] = $"{site.Origin}/*";
                attributes["pkce.code.challenge.method"] = "S256";
                representation["attributes"] = attributes.DeepClone();
            },
            cancellationToken);
        foreach (var (_, scope) in await realm.ScopesOfClientAsync(gateway, ScopeAssignment.Default, cancellationToken))
        {
            await realm.AssignScopeAsync(client, ScopeAssignment.Default, scope, cancellationToken);
        }

        foreach (var (name, scope) in await realm.ScopesOfClientAsync(gateway, ScopeAssignment.Optional, cancellationToken))
        {
            if (!DeskIdentityScopes.NeverGrantedToTheClientSite.Contains(name))
            {
                await realm.AssignScopeAsync(client, ScopeAssignment.Optional, scope, cancellationToken);
            }
        }
    }

    private async Task ReconcileDevelopmentAccountsAsync(CancellationToken cancellationToken)
    {
        if (await realm.FindUserAsync("trader", cancellationToken) is { } trader)
        {
            await GrantAsync(KeycloakRealm.IdentifierOf(trader), [DeskRoles.Client, DeskRoles.Trader], cancellationToken);
        }

        await ReconcileAccountAsync("client", "Option", "Client", isPasswordTemporary: true, [DeskRoles.Client], cancellationToken);
        await ReconcileAccountAsync("trader-webkit", "Webkit", "Trader", isPasswordTemporary: false, [DeskRoles.Client, DeskRoles.Trader], cancellationToken);
        if (settings.LoadTestTraders > 0)
        {
            var traders = Enumerable.Range(1, settings.LoadTestTraders).Select(LoadTestTrader).ToArray<JsonNode>();
            await realm.PostAsync("/partialImport", new JsonObject { ["ifResourceExists"] = "SKIP", ["users"] = new JsonArray(traders) }, cancellationToken);
            await TellAsync($"{settings.LoadTestTraders} load test traders reconciled", cancellationToken);
        }
    }

    private async Task ReconcileAccountAsync(string username, string firstName, string lastName, bool isPasswordTemporary, string[] roles, CancellationToken cancellationToken)
    {
        var user = await realm.FindUserAsync(username, cancellationToken) is { } existing ? KeycloakRealm.IdentifierOf(existing) : null;
        if (user is null)
        {
            user = await realm.CreateAsync("users", AccountOf(username, firstName, lastName, isPasswordTemporary), cancellationToken);
            await TellAsync($"development account {username} created", cancellationToken);
        }

        await GrantAsync(user, roles, cancellationToken);
    }

    private Task TellAsync(string line, CancellationToken cancellationToken) => log.WriteLineAsync(line.AsMemory(), cancellationToken);

    private static JsonObject LoadTestTrader(int number)
    {
        var account = AccountOf(string.Create(CultureInfo.InvariantCulture, $"load-trader-{number:000}"), "Load", string.Create(CultureInfo.InvariantCulture, $"Trader {number}"), isPasswordTemporary: false);
        account["realmRoles"] = new JsonArray(DeskRoles.Client, DeskRoles.Trader);
        return account;
    }

    private static JsonObject AccountOf(string username, string firstName, string lastName, bool isPasswordTemporary) => new()
    {
        ["username"] = username,
        ["enabled"] = true,
        ["emailVerified"] = true,
        ["email"] = $"{username}@pricing.local",
        ["firstName"] = firstName,
        ["lastName"] = lastName,
        ["credentials"] = new JsonArray(new JsonObject { ["type"] = "password", ["value"] = username, ["temporary"] = isPasswordTemporary }),
    };

    private async Task GrantAsync(string user, string[] roles, CancellationToken cancellationToken) =>
        await realm.PostAsync($"/users/{user}/role-mappings/realm", await RolesAsync(roles, cancellationToken), cancellationToken);

    private async Task<JsonArray> RolesAsync(string[] roles, CancellationToken cancellationToken)
    {
        var representations = new JsonArray();
        foreach (var role in roles)
        {
            representations.Add(await realm.FindRoleAsync(role, cancellationToken));
        }

        return representations;
    }

    private async Task<string> ScopeAsync(JsonObject wanted, CancellationToken cancellationToken)
    {
        var name = wanted["name"]!.GetValue<string>();
        if (scopes.TryGetValue(name, out var existing))
        {
            return existing;
        }

        var created = await realm.CreateAsync("client-scopes", wanted, cancellationToken);
        scopes[name] = created;
        await TellAsync($"client scope {name} created", cancellationToken);
        return created;
    }

    private async Task<string> ClientAsync(JsonObject wanted, CancellationToken cancellationToken)
    {
        var clientId = wanted["clientId"]!.GetValue<string>();
        if (await realm.FindClientAsync(clientId, cancellationToken) is { } existing)
        {
            return KeycloakRealm.IdentifierOf(existing);
        }

        var created = await realm.CreateAsync("clients", wanted, cancellationToken);
        await TellAsync($"client {clientId} created", cancellationToken);
        return created;
    }

    private async Task ReviseClientAsync(string clientId, Action<JsonObject> revise, CancellationToken cancellationToken)
    {
        var representation = await realm.FindClientAsync(clientId, cancellationToken) ?? throw new InvalidOperationException($"The realm {settings.Realm} has no client {clientId}.");
        revise(representation);
        await realm.ReplaceAsync($"/clients/{KeycloakRealm.IdentifierOf(representation)}", representation, cancellationToken);
    }
}
