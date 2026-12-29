using DatabaseMigrations;
using HttpApiConventions;
using Messaging.Transports;
using Positions.Adapters;
using Positions.Adapters.Persistence;
using Positions.Api;
using Positions.UseCases;
using Scalar.AspNetCore;
using ServiceDefaults;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();
builder.AddApiSecurity(PositionsApiScopes.All);
builder.Services.AddPositionsUseCases();
builder.Services.AddConventionalOpenApi(
    "Positions API",
    "Positions the desk holds from the trades its clients executed on requests for stream.",
    PositionsApiScopes.All);
builder.Services.AddProblemDetails();
builder.Services.AddGrpc();
builder.Services.AddGrpcHealthChecks();
if (!BuildTimeDocumentGeneration.IsRunning)
{
    builder.AddMessagingTransport();
    builder.Services.AddHttpContextAccessor();
    builder.AddPositionsAdapters(services => services.GetRequiredService<IHttpContextAccessor>().HttpContext?.Request.Headers.Authorization);
}

var app = builder.Build();

if (DatabaseMigrationCommand.IsRequested(args))
{
    await app.Services.MigrateDatabaseAsync<PositionsDbContext>();
    return;
}

if (app.Environment.IsDevelopment())
{
    await app.Services.MigrateDatabaseAsync<PositionsDbContext>();
    app.MapOpenApi().AllowAnonymous();
    app.MapScalarApiReference().AllowAnonymous();
}

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseApiSecurity();
app.MapDefaultEndpoints();
app.MapGroup("/v1")
    .RequireRateLimiting(ApiSecurityHostBuilderExtensions.DefaultRateLimitingPolicy)
    .MapOptionPositionEndpoints();
app.MapGrpcService<GrpcDeliveryPriceService>()
    .RequireScope(PositionsApiScopes.Read)
    .RequireRateLimiting(ApiSecurityHostBuilderExtensions.DefaultRateLimitingPolicy);
app.MapGrpcService<GrpcDeskBookService>()
    .RequireScope(PositionsApiScopes.Read)
    .RequireRateLimiting(ApiSecurityHostBuilderExtensions.DefaultRateLimitingPolicy);
app.MapGrpcHealthChecksService().AllowAnonymous();

await app.RunAsync();
