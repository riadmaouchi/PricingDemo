using DatabaseMigrations;
using HttpApiConventions;
using Messaging.Transports;
using RequestHistory.Adapters;
using RequestHistory.Adapters.DecisionLog;
using RequestHistory.Adapters.Persistence;
using RequestHistory.Api;
using RequestHistory.UseCases;
using Scalar.AspNetCore;
using ServiceDefaults;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();
builder.AddApiSecurity(RequestHistoryApiScopes.All);
builder.Services.AddGrpc();
builder.Services.AddGrpcHealthChecks();
builder.Services.AddRequestHistoryUseCases();
builder.Services.AddConventionalOpenApi(
    "Request history API",
    "Requests for stream the desk settled, kept with their decisions after the quoting engine forgets them.",
    RequestHistoryApiScopes.All);
builder.Services.AddProblemDetails();
if (!BuildTimeDocumentGeneration.IsRunning)
{
    builder.AddMessagingTransport();
    builder.AddRequestHistoryAdapters();
    if (DecisionLogCommand.IsRequested(args))
    {
        builder.AddDecisionLogArchive();
    }
}

var app = builder.Build();

if (DatabaseMigrationCommand.IsRequested(args))
{
    await app.Services.MigrateDatabaseAsync<RequestHistoryDbContext>();
    return;
}

if (DecisionLogCommand.IsRequested(args))
{
    await app.Services.ArchiveDecisionLogAsync();
    return;
}

if (app.Environment.IsDevelopment())
{
    await app.Services.MigrateDatabaseAsync<RequestHistoryDbContext>();
    app.MapOpenApi().AllowAnonymous();
    app.MapScalarApiReference().AllowAnonymous();
}

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseApiSecurity();
app.MapDefaultEndpoints();
app.MapGroup("/v1")
    .RequireRateLimiting(ApiSecurityHostBuilderExtensions.DefaultRateLimitingPolicy)
    .MapArchivedRequestEndpoints();
app.MapGrpcService<GrpcRequestHistoryService>()
    .RequireScope(RequestHistoryApiScopes.Read)
    .RequireRateLimiting(ApiSecurityHostBuilderExtensions.DefaultRateLimitingPolicy);
app.MapGrpcHealthChecksService().AllowAnonymous();

await app.RunAsync();
