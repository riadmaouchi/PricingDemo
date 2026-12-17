using DatabaseMigrations;
using HttpApiConventions;
using Messaging.Transports;
using PricingParameters.Adapters;
using PricingParameters.Adapters.Persistence;
using PricingParameters.Api;
using PricingParameters.UseCases;
using Scalar.AspNetCore;
using ServiceDefaults;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();
builder.AddApiSecurity(PricingParametersApiScopes.All);
builder.Services.AddPricingParametersUseCases();
builder.Services.AddSingleton<PricingParametersChangeMetrics>();
builder.Services.AddConventionalOpenApi(
    "Pricing Parameters API",
    "Versioned market parameters (volatility, rates, dividends) used to value options.",
    PricingParametersApiScopes.All);
builder.Services.AddProblemDetails();
builder.Services.AddGrpc();
builder.Services.AddGrpcHealthChecks();
if (!BuildTimeDocumentGeneration.IsRunning)
{
    builder.AddMessagingTransport();
    builder.AddPricingParametersAdapters();
}

var app = builder.Build();

if (DatabaseMigrationCommand.IsRequested(args))
{
    await app.Services.MigrateDatabaseAsync<PricingParametersDbContext>();
    return;
}

if (app.Environment.IsDevelopment())
{
    await app.Services.MigrateDatabaseAsync<PricingParametersDbContext>();
    app.MapOpenApi().AllowAnonymous();
    app.MapScalarApiReference().AllowAnonymous();
}

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseApiSecurity();
app.MapDefaultEndpoints();
app.MapGroup("/v1")
    .RequireRateLimiting(ApiSecurityHostBuilderExtensions.DefaultRateLimitingPolicy)
    .MapUnderlyingPricingParametersEndpoints();
app.MapGrpcService<GrpcUnderlyingPricingParametersService>()
    .RequireScope(PricingParametersApiScopes.Read)
    .RequireRateLimiting(ApiSecurityHostBuilderExtensions.DefaultRateLimitingPolicy);
app.MapGrpcHealthChecksService().AllowAnonymous();

await app.RunAsync();
