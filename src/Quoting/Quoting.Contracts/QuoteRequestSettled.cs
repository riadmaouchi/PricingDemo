namespace Quoting.Contracts;

public sealed record SettledRequestLeg(
    Guid OptionId,
    string UnderlyingSymbol,
    DateOnly ExpiryDate,
    decimal Strike,
    string Right,
    int Ratio,
    string Direction);

public sealed record SettledRequestDecision(DateTimeOffset DecidedAt, string DecidedBy, string Kind, string Detail);

public sealed record SettledMarkOut(long HorizonInMilliseconds, decimal PackageMid, decimal DeskMarkOutPerPackage, DateTimeOffset ReadAt);

public sealed record QuoteRequestSettled(
    Guid RequestId,
    string ClientId,
    string StrategyName,
    IReadOnlyList<SettledRequestLeg> Legs,
    decimal Quantity,
    DateTimeOffset RequestedAt,
    DateTimeOffset SettledAt,
    string Outcome,
    Guid? TradeId,
    string? TradeSide,
    decimal? TradePrice,
    string? RejectionReason,
    IReadOnlyList<SettledRequestDecision> Decisions,
    IReadOnlyList<SettledMarkOut>? MarkOuts = null,
    decimal? ScreenMidAtTrade = null,
    decimal? DeskDollarDeltaPerPackage = null,
    decimal? LastBid = null,
    decimal? LastAsk = null);
