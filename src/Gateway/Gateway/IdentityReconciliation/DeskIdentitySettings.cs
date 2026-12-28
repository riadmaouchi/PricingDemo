namespace Gateway.IdentityReconciliation;

public sealed record ServiceIdentity(string ClientId, string Name, string Secret, IReadOnlyList<string> GrantedScopes);

public sealed record ClientSiteIdentity(string ClientId, string Origin, string Secret);

public sealed record DeskIdentitySettings
{
    public required Uri KeycloakUrl { get; init; }

    public required string Administrator { get; init; }

    public required string AdministratorPassword { get; init; }

    public required string Realm { get; init; }

    public required string GatewayClientId { get; init; }

    public required string PricingEngineClientId { get; init; }

    public bool HoldsDevelopmentAccounts { get; init; }

    public int LoadTestTraders { get; init; }

    public ClientSiteIdentity? ClientSite { get; init; }

    public IReadOnlyList<ServiceIdentity> Services { get; init; } = [];

    public static DeskIdentitySettings Of(IConfiguration configuration) => new()
    {
        KeycloakUrl = new Uri(Required(configuration, "KEYCLOAK_URL")),
        Administrator = Required(configuration, "KEYCLOAK_ADMIN"),
        AdministratorPassword = Required(configuration, "KEYCLOAK_ADMIN_PASSWORD"),
        Realm = Required(configuration, "REALM"),
        GatewayClientId = Required(configuration, "GATEWAY_CLIENT_ID"),
        PricingEngineClientId = Required(configuration, "PRICING_ENGINE_CLIENT_ID"),
        HoldsDevelopmentAccounts = configuration.GetValue("DEVELOPMENT_ACCOUNTS", false),
        LoadTestTraders = configuration.GetValue("LOAD_TEST_TRADERS", 0),
        ClientSite = configuration["CLIENT_SITE_CLIENT_SECRET"] is { Length: > 0 } clientSiteSecret
            ? new ClientSiteIdentity(Required(configuration, "CLIENT_SITE_CLIENT_ID"), Required(configuration, "CLIENT_SITE_ORIGIN"), clientSiteSecret)
            : null,
        Services =
        [
            .. ServiceOf(configuration, "MARKET_DATA_FEEDER_CLIENT_SECRET", "market-data-feeder", "Market data feeder", "instruments.read"),
            .. ServiceOf(configuration, "QUOTING_BACKTESTER_CLIENT_SECRET", "quoting-backtester", "Quoting backtester", "market-history.read", "request-history.read", "instruments.read", "pricing-parameters.read"),
            .. ServiceOf(configuration, "TOKEN_LEDGER_CLIENT_SECRET", "token-ledger", "Token ledger", "positions.read"),
            .. ServiceOf(configuration, "DESK_MODEL_CONTEXT_CLIENT_SECRET", "desk-model-context", "Desk model context", "backtests.run"),
        ],
    };

    private static IEnumerable<ServiceIdentity> ServiceOf(IConfiguration configuration, string secretVariable, string clientId, string name, params string[] grantedScopes) =>
        configuration[secretVariable] is { Length: > 0 } secret ? [new ServiceIdentity(clientId, name, secret, grantedScopes)] : [];

    private static string Required(IConfiguration configuration, string variable) =>
        configuration[variable] is { Length: > 0 } value ? value : throw new InvalidOperationException($"{variable} is not set.");
}
