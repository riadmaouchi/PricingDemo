using Gateway;
using Gateway.Authentication;
using Gateway.DeskExperience;
using Gateway.DeskModelContext;
using Gateway.DeskPreferences;
using Gateway.OptionChainStreaming;
using Gateway.QuoteRequests;
using Gateway.RequestLimits;
using Gateway.ReverseProxy;
using HttpApiConventions;
using Microsoft.AspNetCore.SignalR;
using ServiceDefaults;
using StackExchange.Redis;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();
builder.AddBackendForFrontendAuthentication();
builder.AddDeskModelContext();
builder.AddKeyedRedisClient(OrleansClusterMembership.ConnectionName);
builder.AddKeyedRedisClient(DeskStateStore.ConnectionName);
builder.ShareSessionKeysAcrossGatewayInstances(DeskStateStore.ConnectionName);
builder.UseOrleansClient(client => client.AddActivityPropagation());
builder.Services.Configure<OptionChainFeedsOptions>(builder.Configuration.GetSection("OptionChainFeeds"));
builder.Services.AddSingleton<IOptionChainUpstream, OrleansOptionChainUpstream>();
builder.Services.AddSingleton<IUnderlyingVenues, OrleansUnderlyingVenues>();
builder.Services.AddSingleton<IChainPricingInputs, OrleansChainPricingInputs>();
builder.Services.AddSingleton<IDeskVolatilityMarks, OrleansDeskVolatilityMarks>();
builder.Services.AddSingleton<IFavouriteChainBook>(services => new ValkeyFavouriteChainBook(services.GetRequiredKeyedService<IConnectionMultiplexer>(DeskStateStore.ConnectionName)));
builder.Services.AddSingleton<OptionChainFeeds>();
builder.Services.AddSingleton<TraderStreamingMetrics>();
builder.Services.AddSingleton<DeskExperienceMetrics>();
builder.AddDeskRequestLimits();
builder.Services.AddSingleton<IRevokedDeskSessions>(services => new ValkeyRevokedDeskSessions(services.GetRequiredKeyedService<IConnectionMultiplexer>(DeskStateStore.ConnectionName)));
builder.Services.AddSignalR(hubs => hubs.AddFilter<RevokedSessionHubFilter>()).AddMessagePackProtocol();
builder.Services.AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"))
    .AddServiceDiscoveryDestinationResolver()
    .AddTransforms(UserAccessTokenForwarding.ForwardUserAccessToken);

builder.Services.AddHsts(options =>
{
    options.MaxAge = TimeSpan.FromDays(365);
    options.IncludeSubDomains = true;
    options.Preload = true;
});

var app = builder.Build();
if (!app.Environment.IsDevelopment())
{
    app.UseHsts();
}

app.UseSecurityResponseHeaders();
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.UseAntiForgeryHeaderOnApiCalls();
app.UseSameOriginHubConnections();
app.MapDefaultEndpoints();
app.MapBackendForFrontendEndpoints();
app.MapFavouriteChainEndpoints();
app.MapWebVitalEndpoints();
app.MapHub<OptionChainHub>(OptionChainHub.Path, hub => hub.CloseOnAuthenticationExpiration = true);
app.MapHub<QuoteRequestHub>(QuoteRequestHub.Path, hub => hub.CloseOnAuthenticationExpiration = true);
app.MapDeskModelContext();
app.MapReverseProxy(proxy => proxy.Use(UserAccessTokenForwarding.EndSessionWithoutUserAccessTokenAsync)).RequireAuthorization();

await app.RunAsync();
