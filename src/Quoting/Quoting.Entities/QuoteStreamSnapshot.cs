namespace Quoting.Entities;

public sealed record QuoteStreamSnapshot(
    Guid RequestId,
    string ClientId,
    string StrategyName,
    IReadOnlyList<StrategyLeg> Legs,
    decimal Quantity,
    DateTimeOffset RequestedAt,
    DateTimeOffset ExpiresAt,
    QuoteStreamStatus Status,
    PricingMode Mode,
    AutomaticPricing AutomaticPricing,
    decimal? ManualBid,
    decimal? ManualAsk,
    long LastPublishedVersion,
    Trade? Trade,
    IReadOnlyList<LegFill> LegFills,
    string? RejectionReason,
    IReadOnlyList<StreamDecision> Decisions,
    double VolatilityShift = 0,
    string? ClientName = null,
    bool HedgesDelta = false,
    IReadOnlyList<LegQuote>? ManualLegQuotes = null);
