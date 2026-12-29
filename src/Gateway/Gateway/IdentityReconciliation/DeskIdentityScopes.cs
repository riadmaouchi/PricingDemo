using System.Text.Json.Nodes;
using Gateway.Authentication;
using Gateway.ClientApi;
using Gateway.DeskModelContext;

namespace Gateway.IdentityReconciliation;

public sealed record ApiAccess(string Scope, string Audience, bool IsGrantedToThePricingEngine = false);

public static class DeskIdentityScopes
{
    public const string DeskRolesScope = "desk-roles";

    public static readonly IReadOnlyList<ApiAccess> OfTheGateway =
    [
        new("positions.read", "positions-api", IsGrantedToThePricingEngine: true),
        new("request-history.read", "request-history-api"),
        new("request-history.read-own", "request-history-api"),
        new("market-history.read", "market-history-recorder", IsGrantedToThePricingEngine: true),
        new("trader-agent.ask", "trader-agent-api"),
        new("market-news.read", "market-news-api", IsGrantedToThePricingEngine: true),
        new("token-ledger.read", "token-ledger-api"),
        new("token-ledger.read-own", "token-ledger-api"),
        new("token-ledger.move", "token-ledger-api"),
        new("backtests.run", "quoting-backtester"),
    ];

    public static readonly IReadOnlySet<string> NeverGrantedToTheClientSite =
        new HashSet<string>(["positions.read", "request-history.read", "trader-agent.ask", "market-news.read", "token-ledger.read", "token-ledger.move", "backtests.run"], StringComparer.Ordinal);

    public static JsonObject DeskRolesOfTheIdentityToken() =>
        ScopeOf(DeskRolesScope, isInTokenScope: false, DeskRolesMapper("desk roles", isInIdentityToken: true));

    public static JsonObject Of(ApiAccess access) =>
        ScopeOf(access.Scope, isInTokenScope: true, AudienceMapper($"{access.Audience}-audience", access.Audience));

    public static JsonObject OfTheDeskModelContext() => ScopeOf(
        DeskModelContextEndpoint.Scope,
        isInTokenScope: true,
        AudienceMapper("desk-model-context-audience", DeskModelContextEndpoint.Audience),
        DeskRolesMapper("desk roles in the access token", isInIdentityToken: false));

    public static JsonObject OfTheClientApi() => ScopeOf(
        ClientApiAccess.Trade.Name,
        isInTokenScope: true,
        AudienceMapper("client-api-audience", ClientApiAccess.Audience),
        DeskRolesMapper("desk roles in the access token", isInIdentityToken: false));

    private static JsonObject ScopeOf(string name, bool isInTokenScope, params JsonNode[] mappers)
    {
        var attributes = new JsonObject { ["include.in.token.scope"] = Written(isInTokenScope) };
        if (isInTokenScope)
        {
            attributes["display.on.consent.screen"] = "false";
        }

        return new JsonObject
        {
            ["name"] = name,
            ["protocol"] = "openid-connect",
            ["attributes"] = attributes,
            ["protocolMappers"] = new JsonArray(mappers),
        };
    }

    private static JsonObject AudienceMapper(string name, string audience) => MapperOf(name, "oidc-audience-mapper", new JsonObject
    {
        ["included.custom.audience"] = audience,
        ["access.token.claim"] = "true",
        ["introspection.token.claim"] = "true",
    });

    private static JsonObject DeskRolesMapper(string name, bool isInIdentityToken) => MapperOf(name, "oidc-usermodel-realm-role-mapper", new JsonObject
    {
        ["claim.name"] = DeskRoles.ClaimType,
        ["multivalued"] = "true",
        ["jsonType.label"] = "String",
        ["id.token.claim"] = Written(isInIdentityToken),
        ["access.token.claim"] = Written(!isInIdentityToken),
        ["userinfo.token.claim"] = Written(isInIdentityToken),
    });

    private static JsonObject MapperOf(string name, string kind, JsonObject settings) => new()
    {
        ["name"] = name,
        ["protocol"] = "openid-connect",
        ["protocolMapper"] = kind,
        ["config"] = settings,
    };

    private static string Written(bool value) => value ? "true" : "false";
}
