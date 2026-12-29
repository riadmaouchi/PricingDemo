using DatabaseMigrations;
using HttpApiConventions;
using Messaging.Transports;
using Scalar.AspNetCore;
using ServiceDefaults;
using TokenLedger.Adapters;
using TokenLedger.Adapters.Persistence;
using TokenLedger.Api;
using TokenLedger.UseCases;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();
builder.AddApiSecurity(TokenLedgerApiScopes.All);
builder.Services.AddTokenLedgerUseCases();
builder.Services.AddConventionalOpenApi(
    "Token ledger API",
    "Accounts of the simulated dollar token of the desk: deposits, issuances, transfers, redemptions, the audit of the reserve and the settlement of the trades, delivery against payment. No real money is involved.",
    TokenLedgerApiScopes.All);
builder.Services.AddProblemDetails();
if (!BuildTimeDocumentGeneration.IsRunning)
{
    var readsTheDesk = builder.Configuration.GetSection("Orleans").Exists();
    builder.AddTokenLedgerAdapters(readsTheDesk);
    if (readsTheDesk)
    {
        builder.AddKeyedRedisClient("orleans-clustering");
        builder.UseOrleansClient(client => client.AddActivityPropagation());
    }

    builder.AddMessagingTransport();
}

var app = builder.Build();

if (DatabaseMigrationCommand.IsRequested(args))
{
    await app.Services.MigrateDatabaseAsync<TokenLedgerDbContext>();
    return;
}

if (app.Environment.IsDevelopment())
{
    await app.Services.MigrateDatabaseAsync<TokenLedgerDbContext>();
    app.MapOpenApi().AllowAnonymous();
    app.MapScalarApiReference().AllowAnonymous();
}

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseApiSecurity();
app.MapDefaultEndpoints();
app.MapGroup("/v1")
    .RequireRateLimiting(ApiSecurityHostBuilderExtensions.DefaultRateLimitingPolicy)
    .MapTokenMovementEndpoints()
    .MapTokenAccountEndpoints()
    .MapOwnAccountEndpoints()
    .MapAccountFreezeEndpoints()
    .MapTokenNetworkEndpoints()
    .MapSettlementEndpoints()
    .MapMarginEndpoints();

await app.RunAsync();
