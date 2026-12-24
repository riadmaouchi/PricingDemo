using Gateway.Authentication;
using ModelContextProtocol.AspNetCore.Authentication;
using ModelContextProtocol.Authentication;

namespace Gateway.DeskModelContext;

public static class DeskModelContextEndpoint
{
    public const string Path = "/mcp";
    public const string Scope = "desk-model-context";
    public const string Audience = "pricing-desk-model-context";
    public const string TraderPolicy = "DeskModelContextTrader";
    public const string BearerScheme = "DeskModelContextBearer";

    public static void AddDeskModelContext(this IHostApplicationBuilder builder)
    {
        var settings = builder.Configuration.GetSection(GatewayAuthenticationOptions.ConfigurationSectionName).Get<GatewayAuthenticationOptions>()
            ?? new GatewayAuthenticationOptions();
        builder.Services.AddMcpServer().WithHttpTransport(transport => transport.Stateless = true).WithTools<DeskReadingTools>().WithTools<HedgeBacktestTools>();
        HedgeBacktester.AddTo(builder);
        builder.Services.AddAuthentication()
            .AddJwtBearer(BearerScheme, options =>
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
                options.ForwardChallenge = McpAuthenticationDefaults.AuthenticationScheme;
            })
            .AddMcp(options => options.ResourceMetadata = new ProtectedResourceMetadata
            {
                ResourceName = "Pricing desk",
                AuthorizationServers = [settings.Authority],
                ScopesSupported = [Scope],
            });
        builder.Services.AddAuthorizationBuilder().AddPolicy(TraderPolicy, policy => policy
            .AddAuthenticationSchemes(BearerScheme)
            .RequireAuthenticatedUser()
            .RequireClaim(DeskRoles.ClaimType, DeskRoles.Trader));
    }

    public static void MapDeskModelContext(this IEndpointRouteBuilder endpoints) =>
        endpoints.MapMcp(Path).RequireAuthorization(TraderPolicy);
}
