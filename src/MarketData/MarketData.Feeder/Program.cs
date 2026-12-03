using FeatureFlags;
using MarketData.Adapters;
using MarketData.Feeder;
using Messaging.Transports;
using ServiceDefaults;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();
builder.AddMessagingTransport();
builder.AddPlatformFeatureFlags();
builder.AddMarketDataAdapters();
builder.Services.Configure<UnderlyingPriceRelayOptions>(builder.Configuration.GetSection("MarketData:Relay"));
builder.Services.AddHostedService<UnderlyingPriceRelayService>();
builder.Services.Configure<OptionChainQuotesRelayOptions>(builder.Configuration.GetSection("MarketData:OptionQuotesRelay"));
builder.Services.AddHostedService<OptionChainQuotesRelayService>();

var app = builder.Build();
app.MapDefaultEndpoints();
await app.RunAsync();
