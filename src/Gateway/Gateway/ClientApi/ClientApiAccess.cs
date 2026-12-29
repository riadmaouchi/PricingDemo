using Gateway.Authentication;
using HttpApiConventions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.OpenApi;

namespace Gateway.ClientApi;

public static class ClientApiAccess
{
    public const string OfferedSetting = "ClientSite:OffersApi";
    public const string Audience = "pricing-client-api";
    public const string BearerScheme = "ClientApiBearer";
    public const string TradePolicy = "client-api-trade";
    public const string ReadOptionsPolicy = "client-api-read-options";
    public static readonly ApiScope Trade = new("quote-requests.trade", "Ask for executable prices and trade them, as the client the token was issued to.");
    public static readonly ApiScope ReadOptions = new("instruments.read", "Browse option contracts and chains.");

    public static bool IsOffered(IConfiguration configuration) =>
        BuildTimeDocumentGeneration.IsRunning
        || (DeskAudience.Of(configuration) == GatewayAudience.Client && configuration.GetValue<bool>(OfferedSetting));

    public static void AddClientApi(this IHostApplicationBuilder builder)
    {
        var settings = builder.Configuration.GetSection(GatewayAuthenticationOptions.ConfigurationSectionName).Get<GatewayAuthenticationOptions>()
            ?? new GatewayAuthenticationOptions();
        builder.Services.AddHttpContextAccessor();
        builder.Services.AddTransient<CallerTokenForwarding>();
        builder.Services.AddHttpClient<ListedOptions>(client => client.BaseAddress = new Uri("https+http://instruments-api"))
            .AddHttpMessageHandler<CallerTokenForwarding>();
        builder.Services.AddProblemDetails();
        builder.Services.AddConventionalOpenApi(
            "Client API",
            "Ask the desk for an executable price on a listed option or a package of them, follow it and trade it, or have the desk trade a quantity over time.",
            [Trade, ReadOptions]);
        builder.Services.Configure<OpenApiOptions>(
            OpenApiConventionsServiceCollectionExtensions.DocumentName,
            document => document.ShouldInclude = operation => operation.RelativePath?.StartsWith("v1/", StringComparison.Ordinal) is true);
        builder.Services.AddAuthentication().AddJwtBearer(BearerScheme, options =>
        {
            options.Authority = settings.Authority;
            if (!string.IsNullOrWhiteSpace(settings.MetadataAddress))
            {
                options.MetadataAddress = settings.MetadataAddress;
            }

            options.RequireHttpsMetadata = settings.RequireHttpsMetadata;
            options.MapInboundClaims = false;
            options.TokenValidationParameters.ValidIssuer = settings.Authority;
            options.TokenValidationParameters.ValidAudience = Audience;
            options.TokenValidationParameters.ClockSkew = TimeSpan.FromSeconds(30);
        });
        builder.Services.AddAuthorizationBuilder()
            .AddPolicy(TradePolicy, policy => AdmitClientsGranted(policy, Trade))
            .AddPolicy(ReadOptionsPolicy, policy => AdmitClientsGranted(policy, ReadOptions));
    }

    public static void MapClientApi(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGroup("/v1").RequireAuthorization(ReadOptionsPolicy).WithMetadata(new RequiredScopeMetadata(ReadOptions)).MapListedOptionEndpoints();
        endpoints.MapGroup("/v1").RequireAuthorization(TradePolicy).WithMetadata(new RequiredScopeMetadata(Trade)).MapClientQuoteRequestEndpoints();
        endpoints.MapGroup("/v1").RequireAuthorization(TradePolicy).WithMetadata(new RequiredScopeMetadata(Trade)).MapClientParentOrderEndpoints();
        endpoints.MapOpenApi("/v1/openapi.json").AllowAnonymous();
    }

    private static void AdmitClientsGranted(AuthorizationPolicyBuilder policy, ApiScope scope) =>
        policy
            .AddAuthenticationSchemes(BearerScheme)
            .RequireAuthenticatedUser()
            .RequireClaim("sub")
            .RequireClaim(DeskRoles.ClaimType, DeskRoles.Client)
            .RequireAssertion(context => ScopeAuthorization.HasScope(context.User, scope.Name));
}
