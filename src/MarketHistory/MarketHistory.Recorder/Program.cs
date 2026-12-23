using DatabaseMigrations;
using HttpApiConventions;
using MarketHistory.Adapters;
using MarketHistory.Adapters.Archive;
using MarketHistory.Adapters.Persistence;
using MarketHistory.Recorder;
using Messaging.Transports;
using ServiceDefaults;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();
builder.AddApiSecurity(MarketHistoryScopes.All);
builder.Services.AddGrpc();
builder.Services.AddGrpcHealthChecks();
builder.AddMessagingTransport();
builder.AddMarketHistoryAdapters();
builder.AddMarketRecording();
builder.AddMarketArchive();

var app = builder.Build();

if (DatabaseMigrationCommand.IsRequested(args))
{
    await app.Services.MigrateDatabaseAsync<MarketHistoryDbContext>();
    await app.Services.KeepTheConfiguredMarketHistoryAsync();
    return;
}

if (MarketArchiveCommand.IsRequested(args))
{
    await app.Services.ArchiveFinishedMarketDaysAsync();
    return;
}

if (app.Environment.IsDevelopment())
{
    await app.Services.MigrateDatabaseAsync<MarketHistoryDbContext>();
    await app.Services.KeepTheConfiguredMarketHistoryAsync();
}

app.UseApiSecurity();
app.MapDefaultEndpoints();
app.MapGrpcService<GrpcMarketHistoryService>()
    .RequireScope(MarketHistoryScopes.Read)
    .RequireRateLimiting(ApiSecurityHostBuilderExtensions.DefaultRateLimitingPolicy);
app.MapGrpcHealthChecksService().AllowAnonymous();

await app.RunAsync();
