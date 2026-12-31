using DatabaseMigrations;
using FeatureFlags;
using HttpApiConventions;
using Instruments.Adapters;
using Instruments.Adapters.Persistence;
using Instruments.Api;
using Instruments.UseCases;
using Messaging.Transports;
using Scalar.AspNetCore;
using ServiceDefaults;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();
builder.AddApiSecurity(InstrumentsApiScopes.All);
builder.Services.AddInstrumentsUseCases();
builder.Services.AddConventionalOpenApi(
    "Instruments API",
    "Reference data of listed option contracts, browsable by chain and by keyset pagination.",
    InstrumentsApiScopes.All);
builder.Services.AddProblemDetails();
builder.Services.AddGrpc(options => options.IgnoreUnknownServices = true);
builder.Services.AddGrpcHealthChecks();
if (!BuildTimeDocumentGeneration.IsRunning)
{
    builder.AddMessagingTransport();
    builder.AddInstrumentsAdapters();
    builder.AddPlatformFeatureFlags();
}

var app = builder.Build();

if (DatabaseMigrationCommand.IsRequested(args))
{
    await app.Services.MigrateDatabaseAsync<InstrumentsDbContext>();
    return;
}

if (ReferenceDataMaintenanceCommands.IsRequested(args))
{
    await app.RunRequestedMaintenanceAsync(args);
    return;
}

if (app.Environment.IsDevelopment())
{
    await app.Services.MigrateDatabaseAsync<InstrumentsDbContext>();
    app.MapOpenApi().AllowAnonymous();
    app.MapScalarApiReference().AllowAnonymous();
}

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseApiSecurity();
app.MapDefaultEndpoints();
var version1 = app.MapGroup("/v1").RequireRateLimiting(ApiSecurityHostBuilderExtensions.DefaultRateLimitingPolicy);
version1.MapOptionChainEndpoints();
version1.MapOptionContractEndpoints();
app.MapGrpcService<GrpcOptionChainCatalogService>()
    .RequireScope(InstrumentsApiScopes.Read)
    .RequireRateLimiting(ApiSecurityHostBuilderExtensions.DefaultRateLimitingPolicy);
app.MapGrpcHealthChecksService().AllowAnonymous();

await app.RunAsync();
