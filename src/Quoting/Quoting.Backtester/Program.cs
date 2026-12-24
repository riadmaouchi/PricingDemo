using HttpApiConventions;
using Quoting.Adapters;
using Quoting.Backtester;
using Quoting.UseCases;
using Scalar.AspNetCore;
using ServiceDefaults;

var builder = WebApplication.CreateBuilder(args);
builder.AddServiceDefaults();
builder.AddApiSecurity(BacktesterScopes.All);
builder.Services.AddConventionalOpenApi(
    "Quoting backtester",
    "Replays the rules of the desk on the recorded market, away from the silo that quotes: nothing is traded.",
    BacktesterScopes.All);
builder.Services.AddProblemDetails();
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddTransient<CompareHedges>();
builder.AddRecordedMarket();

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
    .MapHedgeComparisonEndpoints();

await app.RunAsync();
