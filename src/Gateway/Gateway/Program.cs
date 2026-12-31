using Gateway;
using Gateway.Authentication;
using Gateway.ClientApi;
using Gateway.DeskExperience;
using Gateway.DeskModelContext;
using Gateway.DeskPreferences;
using Gateway.IdentityReconciliation;
using Gateway.OptionChainStreaming;
using Gateway.PricingSheets;
using Gateway.RequestLimits;
using Gateway.ReverseProxy;
using HttpApiConventions;
using Microsoft.AspNetCore.SignalR;
using ServiceDefaults;
using StackExchange.Redis;

if (DeskIdentityReconciliationCommand.IsRequested(args))
{
    await DeskIdentityReconciliationCommand.RunAsync();
    return;
}

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();
builder.AddBackendForFrontendAuthentication();
builder.AddDeskModelContext();
builder.AddKeyedRedisClient(OrleansClusterMembership.ConnectionName);
builder.AddKeyedRedisClient(DeskStateStore.ConnectionName);
builder.ShareSessionKeysAcrossGatewayInstances(DeskStateStore.ConnectionName);
if (!BuildTimeDocumentGeneration.IsRunning)
{
    builder.UseOrleansClient(client => client.AddActivityPropagation());
}

if (ClientApiAccess.IsOffered(builder.Configuration))
{
    builder.AddClientApi();
}

builder.Services.Configure<OptionChainFeedsOptions>(builder.Configuration.GetSection("OptionChainFeeds"));
builder.Services.Configure<ClientSiteOptions>(builder.Configuration.GetSection(ClientSiteOptions.Section));
builder.Services.AddSingleton<IOptionChainUpstream, OrleansOptionChainUpstream>();
builder.Services.AddSingleton<IUnderlyingVenues, OrleansUnderlyingVenues>();
builder.Services.AddSingleton<IChainPricingInputs, OrleansChainPricingInputs>();
builder.Services.AddSingleton<IDeskVolatilityMarks, OrleansDeskVolatilityMarks>();
builder.Services.AddSingleton<IPricingSheetBook>(services => new ValkeyPricingSheetBook(services.GetRequiredKeyedService<IConnectionMultiplexer>(DeskStateStore.ConnectionName)));
builder.Services.AddSingleton<IDeskLayoutBook>(services => new ValkeyDeskLayoutBook(services.GetRequiredKeyedService<IConnectionMultiplexer>(DeskStateStore.ConnectionName)));
builder.Services.AddSingleton<IHandoverBook>(services => new ValkeyHandoverBook(services.GetRequiredKeyedService<IConnectionMultiplexer>(DeskStateStore.ConnectionName)));
builder.Services.AddSingleton<IFavouriteChainBook>(services => new ValkeyFavouriteChainBook(services.GetRequiredKeyedService<IConnectionMultiplexer>(DeskStateStore.ConnectionName)));
builder.Services.AddSingleton<IChainLayoutBook>(services => new ValkeyChainLayoutBook(services.GetRequiredKeyedService<IConnectionMultiplexer>(DeskStateStore.ConnectionName)));
builder.Services.AddSingleton<ISeenGuideBook>(services => new ValkeySeenGuideBook(services.GetRequiredKeyedService<IConnectionMultiplexer>(DeskStateStore.ConnectionName)));
builder.Services.AddSingleton<IWorkspaceBook>(services => new ValkeyWorkspaceBook(services.GetRequiredKeyedService<IConnectionMultiplexer>(DeskStateStore.ConnectionName)));
builder.Services.AddSingleton<OptionChainFeeds>();
builder.Services.AddSingleton<PricingSheetValuation>();
builder.Services.AddSingleton<TraderStreamingMetrics>();
builder.Services.AddSingleton<DeskExperienceMetrics>();
builder.Services.AddActivatedSingleton<BrowserFailureCounts>();
builder.AddDeskRequestLimits();
builder.Services.AddSingleton<ISharedTokenBuckets>(services => new ValkeySharedTokenBuckets(services.GetRequiredKeyedService<IConnectionMultiplexer>(DeskStateStore.ConnectionName), services.GetRequiredService<TimeProvider>()));
builder.Services.AddSingleton<IRevokedDeskSessions>(services => new ValkeyRevokedDeskSessions(services.GetRequiredKeyedService<IConnectionMultiplexer>(DeskStateStore.ConnectionName)));
builder.Services.AddSignalR(hubs => hubs.AddFilter<RevokedSessionHubFilter>()).AddMessagePackProtocol();
builder.Services.AddReverseProxy()
    .LoadFromConfig(builder.Configuration.GetSection("ReverseProxy"))
    .AddServiceDiscoveryDestinationResolver()
    .AddTransforms(UserAccessTokenForwarding.ForwardUserAccessToken)
    .AddTransforms(VenueQuotesForwarding.TellingWhetherVenueQuotesAreShown(VenueQuotesForwarding.ShowsVenueQuotes(
        DeskAudience.Of(builder.Configuration),
        builder.Configuration.GetSection(ClientSiteOptions.Section).Get<ClientSiteOptions>() ?? new ClientSiteOptions())));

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
app.UseSharedDeskRequestLimits();
app.UseRateLimiter();
app.UseAntiForgeryHeaderOnApiCalls();
app.UseSameOriginHubConnections();
app.MapDefaultEndpoints();
app.MapBackendForFrontendEndpoints();
app.MapFavouriteChainEndpoints();
app.MapChainLayoutEndpoints();
app.MapSeenGuideEndpoints();
app.MapWorkspaceEndpoints();
app.MapWebVitalEndpoints();
app.MapScreenDelayEndpoints();
app.MapBrowserFailureEndpoints();
app.MapDeskEndpointsFor(DeskAudience.Of(app.Configuration));
if (ClientApiAccess.IsOffered(app.Configuration))
{
    app.MapClientApi();
}

app.MapReverseProxy(proxy => proxy.Use(UserAccessTokenForwarding.EndSessionWithoutUserAccessTokenAsync)).RequireAuthorization();

await app.RunAsync();
