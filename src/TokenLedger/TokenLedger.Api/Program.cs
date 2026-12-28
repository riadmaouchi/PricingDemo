using DatabaseMigrations;
using HttpApiConventions;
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
    "Accounts of the simulated dollar token of the desk: deposits, issuances, transfers, redemptions and the audit of the reserve. No real money is involved.",
    TokenLedgerApiScopes.All);
builder.Services.AddProblemDetails();
if (!BuildTimeDocumentGeneration.IsRunning)
{
    builder.AddTokenLedgerAdapters();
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
    .MapTokenAccountEndpoints();

await app.RunAsync();
