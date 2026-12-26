using HttpApiConventions;
using Scalar.AspNetCore;
using ServiceDefaults;
using TraderAgent.Adapters;
using TraderAgent.Adapters.Readings;
using TraderAgent.Api;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();
builder.AddApiSecurity(TraderAgentApiScopes.All);
builder.Services.AddConventionalOpenApi(
    "Trader agent API",
    "The desk assistant of a trader: it reads the desk to answer a question and proposes actions the trader approves or rejects.",
    TraderAgentApiScopes.All);
builder.Services.AddProblemDetails();
builder.Services.AddHttpContextAccessor();
builder.Services.AddSingleton<ISignedInTrader, SignedInTrader>();
builder.AddTraderAgent();
if (!BuildTimeDocumentGeneration.IsRunning)
{
    builder.AddKeyedRedisClient(OrleansMembership);
    builder.UseOrleansClient(client => client.AddActivityPropagation());
}

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous();
    app.MapScalarApiReference().AllowAnonymous();
}

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseApiSecurity();
app.MapDefaultEndpoints();
app.MapGroup("/v1")
    .RequireRateLimiting(ApiSecurityHostBuilderExtensions.DefaultRateLimitingPolicy)
    .MapAssistantEndpoints()
    .MapProposalEndpoints();

await app.RunAsync();

public partial class Program
{
    private const string OrleansMembership = "orleans-clustering";
}
