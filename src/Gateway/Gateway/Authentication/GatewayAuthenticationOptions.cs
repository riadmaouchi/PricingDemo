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

    public static readonly string[] DefaultScopes =
    [
        "openid", "profile",
        "instruments.read", "instruments.write", "instruments.import",
        "pricing-parameters.read", "pricing-parameters.write",
        "positions.read",
        "request-history.read", "request-history.read-own",
    ];

    public static readonly string[] ClientSiteScopes =
    [
        "openid", "profile",
        "instruments.read",
        "pricing-parameters.read",
        "request-history.read-own",
    ];

    public IReadOnlyList<string> EffectiveScopes => Scopes.Length > 0 ? Scopes : DefaultScopes;

    public IReadOnlyList<string> ScopesFor(GatewayAudience audience)
    {
        if (Scopes.Length > 0)
        {
            return Scopes;
        }

        return audience == GatewayAudience.Client ? ClientSiteScopes : DefaultScopes;
    }
}
