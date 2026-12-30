namespace RequestHistory.Entities;

public enum RequestOutcome
{
    Traded,
    Cancelled,
    Expired,
    Rejected,
}

public sealed record ArchivedLeg(Guid OptionId, string UnderlyingSymbol, DateOnly ExpiryDate, decimal Strike, string Right, int Ratio, string Direction);

public sealed record ArchivedDecision(DateTimeOffset DecidedAt, string DecidedBy, string Kind, string Detail);

public sealed record ArchivedTrade(Guid TradeId, string ClientSide, decimal Price, decimal? ScreenMidAtTrade = null, decimal? DeskDollarDeltaPerPackage = null);

public sealed record ArchivedMarkOut(long HorizonInMilliseconds, decimal PackageMid, decimal DeskMarkOutPerPackage, DateTimeOffset ReadAt);

public sealed record ArchivedPrices(decimal? Bid, decimal? Ask);

public sealed record ArchivedRequest(
    Guid RequestId,
    string ClientId,
    string StrategyName,
    IReadOnlyList<ArchivedLeg> Legs,
    decimal Quantity,
    DateTimeOffset RequestedAt,
    DateTimeOffset SettledAt,
    RequestOutcome Outcome,
    ArchivedTrade? Trade,
    string? RejectionReason,
    IReadOnlyList<ArchivedDecision> Decisions,
    IReadOnlyList<ArchivedMarkOut>? MarkOuts = null,
    ArchivedPrices? LastPrices = null)
{
    public string UnderlyingSymbol => Legs.Count > 0 ? Legs[0].UnderlyingSymbol : string.Empty;

    public DateTimeOffset? TradedAt => Trade is null ? null : Decisions.LastOrDefault(decision => decision.Kind == "Traded")?.DecidedAt;

    public static RequestOutcome OutcomeOf(string settledStatus) =>
        settledStatus switch
        {
            "Accepted" => RequestOutcome.Traded,
            "Cancelled" => RequestOutcome.Cancelled,
            "Expired" => RequestOutcome.Expired,
            "Rejected" => RequestOutcome.Rejected,
            _ => throw new ArgumentOutOfRangeException(nameof(settledStatus), settledStatus, "A request settles traded, cancelled, expired or rejected."),
        };
}
