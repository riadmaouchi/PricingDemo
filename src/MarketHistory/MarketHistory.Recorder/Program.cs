using DatabaseMigrations;
using MarketHistory.Adapters;
using MarketHistory.Adapters.Persistence;
using Messaging.Transports;
using ServiceDefaults;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();
builder.AddMessagingTransport();
builder.AddMarketHistoryAdapters();
builder.AddMarketRecording();

var app = builder.Build();

if (DatabaseMigrationCommand.IsRequested(args))
{
    await app.Services.MigrateDatabaseAsync<MarketHistoryDbContext>();
    await app.Services.KeepTheConfiguredMarketHistoryAsync();
    return;
}

if (app.Environment.IsDevelopment())
{
    await app.Services.MigrateDatabaseAsync<MarketHistoryDbContext>();
    await app.Services.KeepTheConfiguredMarketHistoryAsync();
}

app.MapDefaultEndpoints();

await app.RunAsync();
