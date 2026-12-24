using DatabaseMigrations;
using HttpApiConventions;
using MarketNews.Adapters;
using MarketNews.Adapters.Persistence;
using MarketNews.Api;
using MarketNews.UseCases;
using Scalar.AspNetCore;
using ServiceDefaults;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();
builder.AddApiSecurity(MarketNewsApiScopes.All);
builder.Services.AddMarketNewsUseCases();
builder.Services.AddConventionalOpenApi(
    "Market news API",
    "What can move the market: the economic calendar of official sources and the announcements of the venues.",
    MarketNewsApiScopes.All);
builder.Services.AddProblemDetails();
if (!BuildTimeDocumentGeneration.IsRunning)
{
    builder.AddMarketNewsAdapters();
}

var app = builder.Build();

if (DatabaseMigrationCommand.IsRequested(args))
{
    await app.Services.MigrateDatabaseAsync<MarketNewsDbContext>();
    return;
}

if (app.Environment.IsDevelopment())
{
    await app.Services.MigrateDatabaseAsync<MarketNewsDbContext>();
    app.MapOpenApi().AllowAnonymous();
    app.MapScalarApiReference().AllowAnonymous();
}

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseApiSecurity();
app.MapDefaultEndpoints();
app.MapGroup("/v1")
    .RequireRateLimiting(ApiSecurityHostBuilderExtensions.DefaultRateLimitingPolicy)
    .MapMarketNewsEndpoints();

await app.RunAsync();
