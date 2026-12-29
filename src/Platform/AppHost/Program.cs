using AppHost;
using Aspire.Hosting.Dotnet;
using Aspire.Hosting.JavaScript;

var builder = DistributedApplication.CreateBuilder(args);

var transportKind = builder.Configuration["Messaging:Transport"] ?? "Nats";
var isTokenOnATestNetwork = bool.TryParse(builder.Configuration["TokenLedger:OnATestNetwork"], out var onATestNetwork) && onATestNetwork;
var isMarketSimulated = bool.TryParse(builder.Configuration["Market:Simulated"], out var simulated) && simulated;
var messagingTransport = MessagingTransportResources.AddConfiguredTransport(builder, transportKind);

var postgres = builder.AddPostgres("postgres").WithDataVolume().WithPgWeb();
var instrumentsDatabase = postgres.AddDatabase("instruments-db");
var pricingParametersDatabase = postgres.AddDatabase("pricing-parameters-db");
var positionsDatabase = postgres.AddDatabase("positions-db");
var requestHistoryDatabase = postgres.AddDatabase("request-history-db");
var marketNewsDatabase = postgres.AddDatabase("market-news-db");
var tokenLedgerDatabase = postgres.AddDatabase("token-ledger-db");
var marketHistoryPostgres = builder.AddPostgres("market-history-postgres").WithImage("timescale/timescaledb", "2.32.2-pg18");
var marketHistoryDatabase = marketHistoryPostgres
    .WithVolume(VolumeNameGenerator.Generate(marketHistoryPostgres, "data"), "/var/lib/postgresql")
    .AddDatabase("market-history-db");

var orleansMembership = builder.AddRedis("orleans-clustering");
var deskState = builder.AddRedis("desk-state").WithDataVolume().WithPersistence(TimeSpan.FromMinutes(1));
TestingTools.AddTestingTools(builder, [orleansMembership, deskState], messagingTransport);
var orleans = builder.AddOrleans("pricing-cluster").WithClustering(orleansMembership).WithGrainStorage("quoting", deskState).WithGrainStorage("desk", deskState).WithReminders(deskState);

var keycloak = builder.AddKeycloak("keycloak", 8080).WithRealmImport("../../../deploy/keycloak").WithDataVolume();
var realmAuthority = ReferenceExpression.Create($"{keycloak.GetEndpoint("http")}/realms/pricing");
var clientSiteSecret = builder.AddParameter("client-site-secret", "pricing-client-site-development-secret", secret: true);

var deskModelContextClientSecret = builder.AddParameter("desk-model-context-client-secret", "desk-model-context-development-secret", secret: true);
var backtesterClientSecret = builder.AddParameter("quoting-backtester-client-secret", "quoting-backtester-development-secret", secret: true);
var tokenLedgerClientSecret = builder.AddParameter("token-ledger-client-secret", "token-ledger-development-secret", secret: true);

var keycloakDeskRoles = builder.AddDotnetProject("keycloak-desk-roles", "../../Gateway/Gateway/Gateway.csproj", options => options.ExcludeLaunchProfile = true)
    .WithArgs("--reconcile-desk-identity")
    .WithEnvironment("KEYCLOAK_URL", keycloak.GetEndpoint("http"))
    .WithEnvironment(context => context.EnvironmentVariables["KEYCLOAK_ADMIN"] = keycloak.Resource.AdminUserNameParameter is { } adminUserName ? adminUserName : "admin")
    .WithEnvironment("KEYCLOAK_ADMIN_PASSWORD", keycloak.Resource.AdminPasswordParameter)
    .WithEnvironment("REALM", "pricing")
    .WithEnvironment("GATEWAY_CLIENT_ID", "pricing-gateway")
    .WithEnvironment("PRICING_ENGINE_CLIENT_ID", "pricing-engine")
    .WithEnvironment("DEVELOPMENT_ACCOUNTS", "true")
    .WithEnvironment("LOAD_TEST_TRADERS", "200")
    .WithEnvironment("CLIENT_SITE_CLIENT_ID", ClientSiteClientId)
    .WithEnvironment("CLIENT_SITE_ORIGIN", ClientSiteOrigin)
    .WithEnvironment("CLIENT_SITE_CLIENT_SECRET", clientSiteSecret)
    .WithEnvironment("QUOTING_BACKTESTER_CLIENT_SECRET", backtesterClientSecret)
    .WithEnvironment("TOKEN_LEDGER_CLIENT_SECRET", tokenLedgerClientSecret)
    .WithEnvironment("DESK_MODEL_CONTEXT_CLIENT_SECRET", deskModelContextClientSecret)
    .WaitFor(keycloak);

var flagd = builder.AddFlagd("flagd").WithBindFileSync("../../../deploy/flagd");

var gatewayClientSecret = builder.AddParameter("gateway-client-secret", "pricing-gateway-development-secret", secret: true);
var pricingEngineClientSecret = builder.AddParameter("pricing-engine-client-secret", "pricing-engine-development-secret", secret: true);

var instrumentsApi = builder.AddDotnetProject("instruments-api", "../../Instruments/Instruments.Api/Instruments.Api.csproj")
    .WithReference(instrumentsDatabase).WaitFor(instrumentsDatabase)
    .WithReference(flagd).WaitFor(flagd)
    .WithEnvironment(AuthorityVariable, realmAuthority)
    .WithEnvironment("Catalogs__Simulated__Enabled", isMarketSimulated.ToString())
    .WaitFor(keycloak)
    .WithMessagingTransport(messagingTransport);

var pricingParametersApi = builder.AddDotnetProject("pricing-parameters-api", "../../PricingParameters/PricingParameters.Api/PricingParameters.Api.csproj")
    .WithReference(pricingParametersDatabase).WaitFor(pricingParametersDatabase)
    .WithEnvironment(AuthorityVariable, realmAuthority)
    .WithEnvironment("MarketSources__Simulated__Enabled", isMarketSimulated.ToString())
    .WaitFor(keycloak)
    .WithMessagingTransport(messagingTransport);

var positionsApi = builder.AddDotnetProject("positions-api", "../../Positions/Positions.Api/Positions.Api.csproj")
    .WithReference(positionsDatabase).WaitFor(positionsDatabase)
    .WithEnvironment(AuthorityVariable, realmAuthority)
    .WaitFor(keycloak)
    .WithMessagingTransport(messagingTransport);

var requestHistoryApi = builder.AddDotnetProject("request-history-api", "../../RequestHistory/RequestHistory.Api/RequestHistory.Api.csproj")
    .WithReference(requestHistoryDatabase).WaitFor(requestHistoryDatabase)
    .WithEnvironment(AuthorityVariable, realmAuthority)
    .WaitFor(keycloak)
    .WithMessagingTransport(messagingTransport);

var tokenLedgerApi = builder.AddDotnetProject("token-ledger-api", "../../TokenLedger/TokenLedger.Api/TokenLedger.Api.csproj")
    .WithReference(tokenLedgerDatabase).WaitFor(tokenLedgerDatabase)
    .WithEnvironment(AuthorityVariable, realmAuthority)
    .WithEnvironment("InternalServices__PositionsGrpc", positionsApi.GetEndpoint(SecureScheme))
    .WithEnvironment("ServiceAuthentication__TokenEndpoint", ReferenceExpression.Create($"{keycloak.GetEndpoint("http")}/realms/pricing/protocol/openid-connect/token"))
    .WithEnvironment("ServiceAuthentication__ClientId", "token-ledger")
    .WithEnvironment("ServiceAuthentication__ClientSecret", tokenLedgerClientSecret)
    .WaitFor(keycloak)
    .WaitForCompletion(keycloakDeskRoles)
    .WithMessagingTransport(messagingTransport);
if (isTokenOnATestNetwork)
{
    var tokenNetwork = builder.AddContainer("token-network", "ghcr.io/foundry-rs/foundry", "v1.7.1")
        .WithEntrypoint("anvil")
        .WithArgs("--host", "0.0.0.0", "--base-fee", "0", "--gas-price", "0", "--disable-min-priority-fee")
        .WithHttpEndpoint(targetPort: 8545, name: "http");
    tokenLedgerApi
        .WithEnvironment("TokenNetwork__Address", tokenNetwork.GetEndpoint("http"))
        .WithEnvironment("TokenNetwork__SignerSecret", builder.AddParameter("token-network-signer-secret", "token-network-signer-development-secret", secret: true))
        .WaitFor(tokenNetwork);
}

var marketNewsApi = builder.AddDotnetProject("market-news-api", "../../MarketNews/MarketNews.Api/MarketNews.Api.csproj")
    .WithReference(marketNewsDatabase).WaitFor(marketNewsDatabase)
    .WithEnvironment(AuthorityVariable, realmAuthority)
    .WaitFor(keycloak);
if (builder.Configuration["MarketNews:FredApiKey"] is { Length: > 0 } fredApiKey)
{
    var fredKey = builder.AddParameter("fred-api-key", fredApiKey, secret: true);
    marketNewsApi.WithEnvironment("MarketNews__FredApiKey", fredKey);
    pricingParametersApi.WithEnvironment("MarketSources__Fred__ApiKey", fredKey);
    positionsApi.WithEnvironment("Settlement__Fred__ApiKey", fredKey);
}

var marketHistoryRecorder = builder.AddDotnetProject("market-history-recorder", "../../MarketHistory/MarketHistory.Recorder/MarketHistory.Recorder.csproj")
    .WithReference(marketHistoryDatabase).WaitFor(marketHistoryDatabase)
    .WithEnvironment(AuthorityVariable, realmAuthority)
    .WaitFor(keycloak)
    .WithMessagingTransport(messagingTransport);

positionsApi.WithEnvironment("InternalServices__MarketHistoryGrpc", marketHistoryRecorder.GetEndpoint(SecureScheme));

var quotingBacktester = builder.AddDotnetProject("quoting-backtester", "../../Quoting/Quoting.Backtester/Quoting.Backtester.csproj")
    .WithEnvironment(AuthorityVariable, realmAuthority)
    .WithEnvironment("InternalServices__MarketHistoryGrpc", marketHistoryRecorder.GetEndpoint(SecureScheme))
    .WithEnvironment("InternalServices__RequestHistoryGrpc", requestHistoryApi.GetEndpoint(SecureScheme))
    .WithEnvironment("InternalServices__InstrumentsGrpc", instrumentsApi.GetEndpoint(SecureScheme))
    .WithEnvironment("InternalServices__PricingParametersGrpc", pricingParametersApi.GetEndpoint(SecureScheme))
    .WithEnvironment("ServiceAuthentication__TokenEndpoint", ReferenceExpression.Create($"{keycloak.GetEndpoint("http")}/realms/pricing/protocol/openid-connect/token"))
    .WithEnvironment("ServiceAuthentication__ClientId", "quoting-backtester")
    .WithEnvironment("ServiceAuthentication__ClientSecret", backtesterClientSecret)
    .WithReference(deskState)
    .WaitFor(keycloak)
    .WaitForCompletion(keycloakDeskRoles);

var feeder = builder.AddDotnetProject("market-data-feeder", "../../MarketData/MarketData.Feeder/MarketData.Feeder.csproj")
    .WithReplicas(2)
    .WithReference(flagd).WaitFor(flagd)
    .WithMessagingTransport(messagingTransport);
if (isMarketSimulated)
{
    feeder.WithEnvironment("MarketData__Sources__0", "Simulated").WithEnvironment("MarketData__Symbols__2", "SPX");
}

if (builder.Configuration["MarketData:Alpaca:ApiKeyId"] is { Length: > 0 } alpacaKeyId && builder.Configuration["MarketData:Alpaca:ApiSecretKey"] is { Length: > 0 } alpacaSecretKey)
{
    var alpacaKey = builder.AddParameter("alpaca-key-id", alpacaKeyId, secret: true);
    var alpacaSecret = builder.AddParameter("alpaca-secret-key", alpacaSecretKey, secret: true);
    feeder.WithEnvironment("MarketData__Alpaca__ApiKeyId", alpacaKey).WithEnvironment("MarketData__Alpaca__ApiSecretKey", alpacaSecret);
    instrumentsApi.WithEnvironment("Catalogs__Alpaca__ApiKeyId", alpacaKey).WithEnvironment("Catalogs__Alpaca__ApiSecretKey", alpacaSecret);
}

var isQuotingOnItsOwnSilos = bool.TryParse(builder.Configuration["Silo:QuotingOnItsOwn"], out var quotesApart) && quotesApart;
var pricingSilo = SiloPlaying(isQuotingOnItsOwnSilos ? "Pricing" : "PricingAndQuoting", "pricing-silo");
if (isQuotingOnItsOwnSilos)
{
    SiloPlaying("Quoting", "quoting-silo").WaitFor(pricingSilo);
}

var foundryResource = builder.Configuration["TraderAgent:FoundryResource"];
var isAssistantSimulated = bool.TryParse(builder.Configuration["TraderAgent:SimulatesTheModel"], out var simulatesTheModel) && simulatesTheModel;
var isAssistantOffered = isAssistantSimulated || !string.IsNullOrWhiteSpace(foundryResource);
tokenLedgerApi.WithReference(orleans.AsClient()).WaitFor(pricingSilo);

var traderAgentApi = builder.AddDotnetProject("trader-agent-api", "../../TraderAgent/TraderAgent.Api/TraderAgent.Api.csproj")
    .WithReference(orleans.AsClient())
    .WithReference(deskState)
    .WaitFor(pricingSilo)
    .WithReference(marketNewsApi)
    .WithReference(positionsApi)
    .WithEnvironment(AuthorityVariable, realmAuthority)
    .WithEnvironment("TraderAgent__Enabled", isAssistantOffered.ToString())
    .WithEnvironment("TraderAgent__SimulatesTheModel", isAssistantSimulated.ToString())
    .WithEnvironment("TraderAgent__FoundryResource", isAssistantSimulated ? "" : foundryResource ?? "")
    .WaitFor(keycloak);
if (isAssistantSimulated)
{
    foreach (var action in (string[])["PullPrice", "ResumePrice", "WidenSpread", "NarrowSpread", "ShiftVolatility", "ChangeDeskMarks", "HaltDesk"])
    {
        traderAgentApi.WithEnvironment($"TraderAgent__Actions__{action}__Autonomy", "Auto").WithEnvironment($"TraderAgent__Actions__{action}__Bound", "2");
    }
}

if (builder.Configuration["TraderAgent:FoundryApiKey"] is { Length: > 0 } foundryApiKey)
{
    traderAgentApi.WithEnvironment("TraderAgent__FoundryApiKey", builder.AddParameter("foundry-api-key", foundryApiKey, secret: true));
}

var gateway = builder.AddDotnetProject("gateway", "../../Gateway/Gateway/Gateway.csproj")
    .WithReplicas(2)
    .WithReference(orleans.AsClient())
    .WithReference(deskState)
    .WaitFor(pricingSilo)
    .WithReference(instrumentsApi)
    .WithReference(pricingParametersApi)
    .WithReference(positionsApi)
    .WithReference(requestHistoryApi)
    .WithReference(marketNewsApi)
    .WithReference(tokenLedgerApi)
    .WithReference(quotingBacktester)
    .WithReference(traderAgentApi)
    .WithEnvironment("Gateway__OffersAssistant", isAssistantOffered.ToString())
    .WithEnvironment(AuthorityVariable, realmAuthority)
    .WithEnvironment("Authentication__ClientSecret", gatewayClientSecret)
    .WithEnvironment("ServiceAuthentication__TokenEndpoint", ReferenceExpression.Create($"{keycloak.GetEndpoint("http")}/realms/pricing/protocol/openid-connect/token"))
    .WithEnvironment("ServiceAuthentication__ClientId", "desk-model-context")
    .WithEnvironment("ServiceAuthentication__ClientSecret", deskModelContextClientSecret)
    .WithEnvironment("ASPNETCORE_FORWARDEDHEADERS_ENABLED", "true")
    .WaitFor(keycloak)
    .WaitForCompletion(keycloakDeskRoles);

var gatewayClient = builder.AddDotnetProject("gateway-client", "../../Gateway/Gateway/Gateway.csproj")
    .WithEndpoint(SecureScheme, endpoint => endpoint.Port = ClientGatewayHttpsPort)
    .WithEndpoint("http", endpoint => endpoint.Port = ClientGatewayHttpPort)
    .WithReference(orleans.AsClient())
    .WithReference(deskState)
    .WaitFor(pricingSilo)
    .WithReference(instrumentsApi)
    .WithReference(pricingParametersApi)
    .WithReference(requestHistoryApi)
    .WithEnvironment(AuthorityVariable, realmAuthority)
    .WithEnvironment("Gateway__Audience", "Client")
    .WithEnvironment("ClientSite__OffersApi", "true")
    .WithEnvironment("Authentication__ClientId", ClientSiteClientId)
    .WithEnvironment("Authentication__ClientSecret", clientSiteSecret)
    .WithEnvironment("ASPNETCORE_FORWARDEDHEADERS_ENABLED", "true")
    .WaitFor(keycloak)
    .WaitForCompletion(keycloakDeskRoles);

builder.AddViteApp("web", "../../../web")
    .WithEndpoint("http", endpoint =>
    {
        endpoint.UriScheme = SecureScheme;
        endpoint.Port = 5173;
        endpoint.TargetPort = 5173;
        endpoint.IsProxied = false;
    })
    .WithEnvironment("GATEWAY_URL", gateway.GetEndpoint("http"))
    .WithReference(gateway)
    .WaitFor(gateway);

var deskPackages = builder.CreateResourceBuilder<JavaScriptInstallerResource>("web-installer");

builder.AddViteApp("web-client", "../../../web")
    .WithNpm(install: false)
    .WaitForCompletion(deskPackages)
    .WithEndpoint("http", endpoint =>
    {
        endpoint.UriScheme = SecureScheme;
        endpoint.Port = ClientSitePort;
        endpoint.TargetPort = ClientSitePort;
        endpoint.IsProxied = false;
    })
    .WithEnvironment("DESK_PORT", ClientSitePort.ToString(System.Globalization.CultureInfo.InvariantCulture))
    .WithEnvironment("DESK_PAGE", "client")
    .WithEnvironment("GATEWAY_URL", gatewayClient.GetEndpoint("http"))
    .WithReference(gatewayClient)
    .WaitFor(gatewayClient);

builder.AddViteApp("web-exploration", "../../../web")
    .WithNpm(install: false)
    .WaitForCompletion(deskPackages)
    .WithEndpoint("http", endpoint =>
    {
        endpoint.UriScheme = SecureScheme;
        endpoint.Port = ExplorationPort;
        endpoint.TargetPort = ExplorationPort;
        endpoint.IsProxied = false;
    })
    .WithEnvironment("DESK_PORT", ExplorationPort.ToString(System.Globalization.CultureInfo.InvariantCulture))
    .WithEnvironment("DESK_PAGE", "exploration");

await builder.Build().RunAsync();
return;

IResourceBuilder<DotnetProjectResource> SiloPlaying(string role, string name) => builder.AddDotnetProject(name, "../../Pricing/Pricing.Silo/Pricing.Silo.csproj")
    .WithReplicas(2)
    .WithEnvironment("Silo__Role", role)
    .WithReference(orleans)
    .WaitFor(orleansMembership)
    .WithReference(deskState)
    .WaitFor(deskState)
    .WithReference(instrumentsApi)
    .WithReference(pricingParametersApi)
    .WithEnvironment("InternalServices__InstrumentsGrpc", instrumentsApi.GetEndpoint(SecureScheme))
    .WithEnvironment("InternalServices__PricingParametersGrpc", pricingParametersApi.GetEndpoint(SecureScheme))
    .WithEnvironment("InternalServices__MarketHistoryGrpc", marketHistoryRecorder.GetEndpoint(SecureScheme))
    .WithEnvironment("InternalServices__MarketNewsGrpc", marketNewsApi.GetEndpoint(SecureScheme))
    .WithEnvironment("InternalServices__PositionsGrpc", positionsApi.GetEndpoint(SecureScheme))
    .WithEnvironment("Quoting__HedgeOrderBooks__Enabled", (!isMarketSimulated).ToString())
    .WithEnvironment("Quoting__HedgeOrderBooks__Simulated", isMarketSimulated.ToString())
    .WithEnvironment("ServiceAuthentication__TokenEndpoint", ReferenceExpression.Create($"{keycloak.GetEndpoint("http")}/realms/pricing/protocol/openid-connect/token"))
    .WithEnvironment("ServiceAuthentication__ClientId", "pricing-engine")
    .WithEnvironment("ServiceAuthentication__ClientSecret", pricingEngineClientSecret)
    .WaitFor(keycloak)
    .WithMessagingTransport(messagingTransport);

internal static partial class Program
{
    private const string ClientSiteClientId = "pricing-client-site";
    private const string SecureScheme = "https";
    private const int ClientSitePort = 5174;
    private const int ExplorationPort = 5175;
    private const string ClientSiteOrigin = "https://localhost:5174";
    private const int ClientGatewayHttpsPort = 7142;
    private const int ClientGatewayHttpPort = 7143;
}

internal static partial class Program
{
    private const string AuthorityVariable = "Authentication__Authority";
}
