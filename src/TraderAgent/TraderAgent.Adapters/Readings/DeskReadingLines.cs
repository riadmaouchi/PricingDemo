using Pricing.Contracts;
using Quoting.Contracts;

namespace TraderAgent.Adapters.Readings;

public sealed record SpotSample(DateTimeOffset At, double Price);

public sealed record SpotReading(string UnderlyingSymbol, double? CompositeSpot, DateTimeOffset? QuotedAt, double? PriceADayBefore, IReadOnlyList<SpotSample> LastDay);

public sealed record VenueReading(string Venue, double? SpotPrice, DateTimeOffset? SpotQuotedAt, bool IsSpotFresh, DateTimeOffset? OptionsQuotedAt, int QuotedExpiries, bool AreOptionsFresh)
{
    public static VenueReading Of(VenueHealthLine line) =>
        new(line.Venue, Finite.OrNothing(line.SpotPrice), line.SpotQuotedAt, line.IsSpotFresh, line.OptionsQuotedAt, line.QuotedExpiries, line.AreOptionsFresh);
}

public sealed record DeskMarksChangeLine(DateTimeOffset ChangedAt, string ChangedBy, double AtTheMoneyShift, double SkewShift, string? Reason);

public sealed record DeskMarksReading(string UnderlyingSymbol, DateOnly ExpiryDate, double AtTheMoneyShift, double SkewShift, IReadOnlyList<DeskMarksChangeLine> LatestChanges)
{
    public static DeskMarksReading Of(string underlyingSymbol, DeskVolatilityMarksView marks) =>
        new(
            underlyingSymbol,
            marks.ExpiryDate,
            marks.AtTheMoneyShift,
            marks.SkewShift,
            [.. marks.Revisions.Select(revision => new DeskMarksChangeLine(revision.ChangedAt, revision.ChangedBy, revision.AtTheMoneyShift, revision.SkewShift, revision.Reason))]);
}

public sealed record ChainInputsReading(
    string UnderlyingSymbol,
    DateOnly ExpiryDate,
    double? SpotPrice,
    double? Forward,
    double? YearsToExpiry,
    string VolatilitySource,
    double? AtTheMoneyVolatility,
    int SmileStrikes,
    string CarrySource,
    double? RiskFreeRate,
    double? DividendYield,
    double? DiscountFactor,
    long ParametersVersion,
    double? ParametersVolatility,
    bool ForcesVolatility,
    bool ForcesCarry)
{
    public static ChainInputsReading Of(string underlyingSymbol, DateOnly expiryDate, PricingInputsReading inputs) =>
        new(
            underlyingSymbol,
            expiryDate,
            Finite.OrNothing(inputs.SpotPrice),
            Finite.OrNothing(inputs.Forward),
            Finite.OrNothing(inputs.YearsToExpiry),
            inputs.VolatilitySource,
            Finite.OrNothing(inputs.AtTheMoneyVolatility),
            inputs.SmileStrikes,
            inputs.CarrySource,
            Finite.OrNothing(inputs.RiskFreeRate),
            Finite.OrNothing(inputs.DividendYield),
            Finite.OrNothing(inputs.DiscountFactor),
            inputs.ParametersVersion,
            Finite.OrNothing(inputs.ParametersVolatility),
            inputs.ForcesVolatility,
            inputs.ForcesCarry);
}

public sealed record RequestLine(
    Guid RequestId,
    string UnderlyingSymbol,
    DateOnly ExpiryDate,
    decimal Strike,
    string Right,
    string Strategy,
    decimal Quantity,
    string Status,
    decimal? Bid,
    decimal? Ask,
    DateTimeOffset ExpiresAt)
{
    public static RequestLine Of(QuoteStreamView view) =>
        new(view.RequestId, view.UnderlyingSymbol, view.ExpiryDate, view.Strike, view.Right, view.StrategyName, view.Quantity, view.Status, view.Bid, view.Ask, view.ExpiresAt);
}

public sealed record LegTrace(
    double? DeskFairValue,
    double? MarketTheoreticalValue,
    double? ModelVolatility,
    double? Vega,
    double? Forward,
    double? SpotPrice,
    long ParametersVersion,
    long DeskMarksVersion,
    string? VolatilitySource,
    string? CarrySource,
    decimal? ScreenBid,
    decimal? ScreenAsk)
{
    public static LegTrace Of(LegPricingView leg) =>
        new(
            Finite.OrNothing(leg.TheoreticalValue),
            Finite.OrNothing(leg.MarketTheoreticalValue),
            Finite.OrNothing(leg.ModelVolatility),
            Finite.OrNothing(leg.Vega),
            Finite.OrNothing(leg.Forward),
            Finite.OrNothing(leg.SpotPrice),
            leg.ParametersVersion,
            leg.DeskMarksVersion,
            leg.VolatilitySource,
            leg.CarrySource,
            leg.ScreenBid,
            leg.ScreenAsk);
}

public sealed record DecisionLine(DateTimeOffset At, string DecidedBy, string Kind, string Detail);

public sealed record RequestPricingReading(
    RequestLine Request,
    string PricingMode,
    long QuoteVersion,
    double? TheoreticalValue,
    decimal TickSize,
    int HalfSpreadInTicks,
    int SkewInTicks,
    int SizeTicksOnBid,
    int SizeTicksOnAsk,
    double VolatilityShiftInPoints,
    decimal? ScreenBid,
    decimal? ScreenAsk,
    string? TradeSide,
    decimal? TradePrice,
    string? RejectionReason,
    IReadOnlyList<LegTrace> PricedWith,
    IReadOnlyList<DecisionLine> LatestDecisions)
{
    private const int MostDecisions = 40;

    public static RequestPricingReading Of(QuoteStreamView view) =>
        new(
            RequestLine.Of(view),
            view.Mode,
            view.QuoteVersion,
            Finite.OrNothing(view.TheoreticalValue),
            view.TickSize,
            view.HalfSpreadInTicks,
            view.SkewInTicks,
            view.SizeTicksOnBid,
            view.SizeTicksOnAsk,
            view.VolatilityShift,
            view.ScreenBid,
            view.ScreenAsk,
            view.TradeSide,
            view.TradePrice,
            view.RejectionReason,
            [.. (view.PricedWith ?? []).Select(LegTrace.Of)],
            [.. view.Decisions.TakeLast(MostDecisions).Select(decision => new DecisionLine(decision.At, DeciderOf(view, decision), decision.Kind, decision.Detail))]);

    private static string DeciderOf(QuoteStreamView view, QuoteStreamDecision decision) =>
        decision.DecidedBy == view.ClientId || decision.DecidedBy == view.ClientName ? "client" : decision.DecidedBy;
}

public sealed record DeskReading(
    bool IsHalted,
    DateTimeOffset? HaltedAt,
    string? HaltedBy,
    string? HaltReason,
    IReadOnlyList<DeskUnderlyingExposure> Exposure,
    decimal MaximumNetDollarDeltaPerUnderlying,
    decimal NetVegaPerVolatilityPoint,
    decimal MaximumNetVegaPerVolatilityPoint);

internal static class Finite
{
    public static double? OrNothing(double value) => double.IsFinite(value) ? value : null;
}
