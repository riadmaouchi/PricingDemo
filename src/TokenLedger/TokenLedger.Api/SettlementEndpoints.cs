using HttpApiConventions;
using Microsoft.AspNetCore.Http.HttpResults;
using TokenLedger.Entities;
using TokenLedger.UseCases;

namespace TokenLedger.Api;

public sealed record TradeSettlementResponse(
    Guid TradeId,
    string Buyer,
    string Seller,
    Guid OptionId,
    string UnderlyingSymbol,
    DateOnly ExpiryDate,
    decimal Strike,
    string Right,
    decimal Quantity,
    decimal Premium,
    DateTimeOffset TradedAt,
    DateTimeOffset? SettledAt)
{
    public static TradeSettlementResponse Of(TradeSettlement settlement) =>
        new(
            settlement.TradeId,
            settlement.Buyer,
            settlement.Seller,
            settlement.Option.OptionId,
            settlement.Option.UnderlyingSymbol,
            settlement.Option.ExpiryDate,
            settlement.Option.Strike,
            settlement.Option.Right,
            settlement.Quantity,
            settlement.Premium,
            settlement.TradedAt,
            settlement.SettledAt);
}

public sealed record OptionHoldingResponse(Guid OptionId, string UnderlyingSymbol, DateOnly ExpiryDate, decimal Strike, string Right, decimal Quantity)
{
    public static OptionHoldingResponse Of(OptionHolding holding) =>
        new(holding.Option.OptionId, holding.Option.UnderlyingSymbol, holding.Option.ExpiryDate, holding.Option.Strike, holding.Option.Right, holding.Quantity);
}

public sealed record SettlementOpeningResponse(string ReferenceToken, [property: WordsOf<PegStatus>] string Peg, bool IsOpen)
{
    public static SettlementOpeningResponse Of(SettlementOpening opening) => new(opening.ReferenceToken, opening.Peg.ToString(), opening.IsOpen);
}

public static class SettlementEndpoints
{
    public static IEndpointRouteBuilder MapSettlementEndpoints(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGroup("/settlements").WithTags("Settlements")
            .MapGet("/", ListSettlementsAsync)
            .WithName("listSettlements")
            .WithSummary($"List the latest trades and whether they are settled, newest first, at most {BrowseSettlements.MostSettlements}. A trade without a settlement time waits for the tokens of its buyer.")
            .RequireScope(TokenLedgerApiScopes.Read);
        endpoints.MapGroup("/settlement-opening").WithTags("Settlements")
            .MapGet("/", ReadOpeningAsync)
            .WithName("readSettlementOpening")
            .WithSummary("Tell whether trades and results are settled now: nothing is while the reference stablecoin has lost its peg. An unknown peg does not stop the settlement.")
            .RequireScope(TokenLedgerApiScopes.Read);
        endpoints.MapGroup("/accounts").WithTags("Accounts")
            .MapGet("/{accountId}/options", ListOptionsAsync)
            .WithName("listDeliveredOptions")
            .WithSummary("List the options delivered to an account against their payment, negative when the account sold them.")
            .RequireScope(TokenLedgerApiScopes.Read);
        return endpoints;
    }

    private static async Task<Ok<IReadOnlyList<TradeSettlementResponse>>> ListSettlementsAsync(
        BrowseSettlements settlements, CancellationToken cancellationToken, string? accountId = null, bool awaitingOnly = false, int count = 50)
    {
        var listed = await settlements.ListAsync(accountId, awaitingOnly, count, cancellationToken);
        return TypedResults.Ok((IReadOnlyList<TradeSettlementResponse>)[.. listed.Select(TradeSettlementResponse.Of)]);
    }

    private static async Task<Ok<SettlementOpeningResponse>> ReadOpeningAsync(ReadSettlementOpening opening, CancellationToken cancellationToken) =>
        TypedResults.Ok(SettlementOpeningResponse.Of(await opening.ReadAsync(cancellationToken)));

    private static async Task<Ok<IReadOnlyList<OptionHoldingResponse>>> ListOptionsAsync(string accountId, BrowseSettlements settlements, CancellationToken cancellationToken)
    {
        var holdings = await settlements.ListHoldingsAsync(accountId, cancellationToken);
        return TypedResults.Ok((IReadOnlyList<OptionHoldingResponse>)[.. holdings.Select(OptionHoldingResponse.Of)]);
    }
}
