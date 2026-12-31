using HttpApiConventions;
using RequestHistory.Entities;

namespace RequestHistory.Api;

public sealed record ArchivedLegResponse(Guid OptionId, string UnderlyingSymbol, DateOnly ExpiryDate, decimal Strike, string Right, int Ratio, string Direction);

public sealed record ArchivedDecisionResponse(DateTimeOffset DecidedAt, string DecidedBy, string Kind, string Detail);

public sealed record ArchivedMarkOutResponse(long HorizonInMilliseconds, decimal PackageMid, decimal DeskMarkOutPerPackage, DateTimeOffset ReadAt);

public sealed record ClientMarkOutResponse(string ClientId, long HorizonInMilliseconds, int Trades, decimal DeskMarkOut)
{
    public static ClientMarkOutResponse Of(ClientMarkOut markOut) => new(markOut.ClientId, markOut.HorizonInMilliseconds, markOut.Trades, markOut.DeskMarkOut);
}

public sealed record ClientProfitResponse(string ClientId, int Trades, int MeasuredTrades, decimal MarginAtTrade, decimal MarketMove, decimal TradedDollarDelta)
{
    public static ClientProfitResponse Of(ClientProfit profit) =>
        new(profit.ClientId, profit.Trades, profit.MeasuredTrades, profit.MarginAtTrade, profit.MarketMove, profit.TradedDollarDelta);
}

public sealed record ArchivedRequestResponse(
    Guid RequestId,
    string ClientId,
    string StrategyName,
    string UnderlyingSymbol,
    IReadOnlyList<ArchivedLegResponse> Legs,
    decimal Quantity,
    DateTimeOffset RequestedAt,
    DateTimeOffset SettledAt,
    [property: WordsOf<RequestOutcome>] string Outcome,
    Guid? TradeId,
    string? TradeSide,
    decimal? TradePrice,
    string? RejectionReason,
    IReadOnlyList<ArchivedDecisionResponse> Decisions,
    IReadOnlyList<ArchivedMarkOutResponse> MarkOuts,
    decimal? LastBid = null,
    decimal? LastAsk = null)
{
    public static ArchivedRequestResponse Of(ArchivedRequest request) =>
        new(
            request.RequestId,
            request.ClientId,
            request.StrategyName,
            request.UnderlyingSymbol,
            [.. request.Legs.Select(leg => new ArchivedLegResponse(leg.OptionId, leg.UnderlyingSymbol, leg.ExpiryDate, leg.Strike, leg.Right, leg.Ratio, leg.Direction))],
            request.Quantity,
            request.RequestedAt,
            request.SettledAt,
            request.Outcome.ToString(),
            request.Trade?.TradeId,
            request.Trade?.ClientSide,
            request.Trade?.Price,
            request.RejectionReason,
            [.. request.Decisions.Select(decision => new ArchivedDecisionResponse(decision.DecidedAt, decision.DecidedBy, decision.Kind, decision.Detail))],
            [.. (request.MarkOuts ?? []).Select(point => new ArchivedMarkOutResponse(point.HorizonInMilliseconds, point.PackageMid, point.DeskMarkOutPerPackage, point.ReadAt))],
            request.LastPrices?.Bid,
            request.LastPrices?.Ask);
}

public sealed record OwnRequestResponse(
    Guid RequestId,
    string StrategyName,
    string UnderlyingSymbol,
    IReadOnlyList<ArchivedLegResponse> Legs,
    decimal Quantity,
    DateTimeOffset RequestedAt,
    DateTimeOffset SettledAt,
    [property: WordsOf<RequestOutcome>] string Outcome,
    Guid? TradeId,
    string? TradeSide,
    decimal? TradePrice,
    string? RejectionReason,
    decimal? ScreenMidAtTrade = null,
    DateTimeOffset? TradedAt = null)
{
    public static OwnRequestResponse Of(ArchivedRequest request, bool showsVenueQuotes = false) =>
        new(
            request.RequestId,
            request.StrategyName,
            request.UnderlyingSymbol,
            [.. request.Legs.Select(leg => new ArchivedLegResponse(leg.OptionId, leg.UnderlyingSymbol, leg.ExpiryDate, leg.Strike, leg.Right, leg.Ratio, leg.Direction))],
            request.Quantity,
            request.RequestedAt,
            request.SettledAt,
            request.Outcome.ToString(),
            request.Trade?.TradeId,
            request.Trade?.ClientSide,
            request.Trade?.Price,
            request.RejectionReason,
            showsVenueQuotes ? request.Trade?.ScreenMidAtTrade : null,
            request.TradedAt);
}
