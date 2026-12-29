namespace Gateway.Authentication;

public sealed class GatewayAuthenticationOptions
{
    public const string ConfigurationSectionName = "Authentication";

    public string Authority { get; set; } = "http://localhost:8080/realms/pricing";

    public string? MetadataAddress { get; set; }

    public string ClientId { get; set; } = "pricing-gateway";

    public string ClientSecret { get; set; } = string.Empty;

    public bool RequireHttpsMetadata { get; set; } = true;

    public string[] Scopes { get; set; } = [];

    public string ApiScopePrefix { get; set; } = string.Empty;

    public DeskRolesSource DeskRolesFrom { get; set; } = DeskRolesSource.UserInfo;

    private const string RefreshTokenScope = "offline_access";

    private static string[] SignInScopes => ["openid", "profile"];

    public static string[] DefaultScopes =>
    [
        "openid", "profile",
        "instruments.read", "instruments.write", "instruments.import",
        "pricing-parameters.read", "pricing-parameters.write",
        "positions.read",
        "request-history.read", "request-history.read-own",
        "market-history.read",
        "trader-agent.ask",
        "market-news.read",
        "token-ledger.read", "token-ledger.move",
        "backtests.run",
    ];

    public static string[] ClientSiteScopes =>
    [
        "openid", "profile",
        "instruments.read",
        "pricing-parameters.read",
        "request-history.read-own",
        "token-ledger.read-own",
    ];

    public IReadOnlyList<string> EffectiveScopes => Scopes.Length > 0 ? Scopes : DefaultScopes;

    public IReadOnlyList<string> ScopesFor(GatewayAudience audience)
    {
        if (Scopes.Length > 0)
        {
            return Scopes;
        }

        var scopes = audience == GatewayAudience.Client ? ClientSiteScopes : DefaultScopes;
        return DeskRolesFrom == DeskRolesSource.IdentityToken
            ? [.. scopes.Select(NamedByTheIdentityProvider), RefreshTokenScope]
            : [.. scopes.Select(NamedByTheIdentityProvider)];
    }

    private string NamedByTheIdentityProvider(string scope) => SignInScopes.Contains(scope) ? scope : $"{ApiScopePrefix}{scope}";
}
