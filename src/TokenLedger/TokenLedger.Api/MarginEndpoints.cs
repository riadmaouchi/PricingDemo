using HttpApiConventions;
using Microsoft.AspNetCore.Http.HttpResults;
using TokenLedger.Entities;
using TokenLedger.UseCases;

namespace TokenLedger.Api;

public sealed record ClientMarginResponse(string AccountId, bool IsMeasured, decimal? Required, decimal Pledged, decimal Haircut, decimal CollateralValue, decimal? TokensMissing)
{
    public static ClientMarginResponse Of(ClientMargin margin) =>
        new(margin.AccountId, margin.IsMeasured, margin.Required, margin.Pledged, margin.Haircut, margin.CollateralValue, margin.TokensMissing);
}

public sealed record MarginCallResponse(string AccountId, decimal TokensMissing, DateTimeOffset CalledAt, DateTimeOffset DueAt, DateTimeOffset? MetAt, bool IsOverdue)
{
    public static MarginCallResponse Of(MarginCall call, DateTimeOffset now) =>
        new(call.AccountId, call.TokensMissing, call.CalledAt, call.DueAt, call.MetAt, call.IsOverdueAt(now));
}

public static class MarginEndpoints
{
    public static IEndpointRouteBuilder MapMarginEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGroup("/accounts").WithTags("Margin")
            .MapGet("/{accountId}/margin", MeasureMarginAsync)
            .WithName("measureMargin")
            .WithSummary("Measure what an account must pledge for the options it sold: its worst debt over the market moves, against its pledged tokens after their haircut. Not measured while the market of one of these options is unknown.")
            .RequireScope(TokenLedgerApiScopes.Read);
        endpoints.MapGroup("/margin-calls").WithTags("Margin")
            .MapGet("/", ListCallsAsync)
            .WithName("listMarginCalls")
            .WithSummary($"List the latest margin calls, newest first, at most {BrowseMarginCalls.MostCalls}. A call is open until the pledge covers the margin again.")
            .RequireScope(TokenLedgerApiScopes.Read);
        return endpoints;
    }

    private static async Task<Ok<ClientMarginResponse>> MeasureMarginAsync(string accountId, MeasureMargins margins, CancellationToken cancellationToken) =>
        TypedResults.Ok(ClientMarginResponse.Of(await margins.MeasureAsync(accountId, cancellationToken)));

    private static async Task<Ok<IReadOnlyList<MarginCallResponse>>> ListCallsAsync(
        BrowseMarginCalls calls, TimeProvider timeProvider, CancellationToken cancellationToken, string? accountId = null, bool openOnly = false, int count = 50)
    {
        var listed = await calls.ListAsync(accountId, openOnly, count, cancellationToken);
        return TypedResults.Ok((IReadOnlyList<MarginCallResponse>)[.. listed.Select(call => MarginCallResponse.Of(call, timeProvider.GetUtcNow()))]);
    }
}
