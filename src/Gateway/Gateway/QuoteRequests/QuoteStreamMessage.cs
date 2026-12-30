using System.Globalization;
using Quoting.Contracts;

namespace Gateway.QuoteRequests;

public sealed record QuoteStreamMessage(
    string RequestId,
    string ClientId,
    string OptionId,
    string UnderlyingSymbol,
    string ExpiryDate,
    string Strike,
    string Right,
    string Quantity,
    string Status,
    string Mode,
    int HalfSpreadInTicks,
    int SkewInTicks,
    string? Bid,
    string? Ask,
    long QuoteVersion,
    long? ValidUntilUnixMilliseconds,
    double TheoreticalValue,
    string TickSize,
    long ExpiresAtUnixMilliseconds,
    string? TradeSide,
    string? TradePrice,
    int SizeTicksOnBid,
    int SizeTicksOnAsk,
    string? ScreenBid,
    string? ScreenAsk,
    string? RejectionReason,
    QuoteDecisionMessage[] Decisions,
    string StrategyName,
    StrategyLegMessage[] Legs,
    DeskPricingMessage? DeskPricing = null,
    string? ClientName = null,
    string? ScreenMidAtTrade = null,
    bool HedgesDelta = false,
    DeltaHedgeMessage? DeltaHedge = null,
    LegQuoteMessage[]? ManualLegQuotes = null,
    LastLookMessage? LastLook = null,
    string[]? Actions = null,
    string? HandledBy = null);

public sealed record LastLookMessage(long QuoteValidityMilliseconds, long MarketDataToleranceMilliseconds, LastLookHitMessage[] Hits);

public sealed record LastLookHitMessage(
    long AtUnixMilliseconds,
    string Side,
    long SeenVersion,
    string? SeenPrice,
    long? ServedVersion,
    string? ServedPrice,
    string Outcome,
    string? ImprovementForTheClient,
    string? Refusal);

public sealed record LegQuoteMessage(Guid OptionId, string Bid, string Ask);

public sealed record DeltaHedgeMessage(string Side, string Units, string Price);

public sealed record DeskPricingMessage(double VolatilityShift, LegPricingMessage[] PricedWith, string DeskDollarDeltaIfClientBuys, string DeskVegaIfClientBuys);

public sealed record LegPricingMessage(
    string OptionId,
    double TheoreticalValue,
    double ModelVolatility,
    double Vega,
    double Forward,
    double SpotPrice,
    long ParametersVersion,
    string VolatilitySource,
    string CarrySource,
    double MarketTheoreticalValue = 0,
    long DeskMarksVersion = 0,
    string? ScreenBid = null,
    string? ScreenAsk = null);

public sealed record StrategyLegMessage(Guid OptionId, string Strike, string Right, int Ratio, string Direction, string? ExpiryDate = null);

public sealed record DeskExpiryVegaMessage(string UnderlyingSymbol, string ExpiryDate, string VegaPerVolatilityPoint);

public sealed record DeskNearExpiryLossMessage(string UnderlyingSymbol, string ExpiryDate, string Loss);

public sealed record DeskExposureMessage(string UnderlyingSymbol, string DollarDelta, string VegaPerVolatilityPoint);

public sealed record BlotterChangesMessage(bool IsSnapshot, QuoteStreamMessage[] Changed, string[] Removed)
{
    public static BlotterChangesMessage Of(BlotterChanges changes) =>
        new(changes.IsSnapshot, [.. changes.Changed.Select(QuoteStreamMessages.ToDeskMessage)], [.. changes.Removed.Select(requestId => requestId.ToString())]);
}

public sealed record AutoPricingRuleMessage(
    string? UnderlyingSymbol,
    string MinimumQuantity,
    int HalfSpreadInTicks,
    int SkewInTicks,
    int MinimumEdgeInTicks,
    double? MinimumAbsoluteDelta,
    double? MaximumAbsoluteDelta,
    string? ClientTier = null,
    int MaximumInventorySkewInTicks = 0,
    int MaximumVegaSkewInTicks = 0,
    int EventWideningInTicks = 0)
{
    public static AutoPricingRuleMessage Of(AutoPricingRuleLine line) =>
        new(line.UnderlyingSymbol, line.MinimumQuantity.ToString(CultureInfo.InvariantCulture), line.HalfSpreadInTicks, line.SkewInTicks, line.MinimumEdgeInTicks, line.MinimumAbsoluteDelta, line.MaximumAbsoluteDelta, line.ClientTier, line.MaximumInventorySkewInTicks, line.MaximumVegaSkewInTicks, line.EventWideningInTicks);

    public static AutoPricingRuleLine[]? ToLines(AutoPricingRuleMessage?[]? rules)
    {
        if (rules is null || rules.Any(rule => rule is null))
        {
            return null;
        }

        var lines = new List<AutoPricingRuleLine>();
        foreach (var rule in rules)
        {
            if (!decimal.TryParse(rule!.MinimumQuantity, NumberStyles.Number, CultureInfo.InvariantCulture, out var minimumQuantity))
            {
                return null;
            }

            lines.Add(new AutoPricingRuleLine(rule.UnderlyingSymbol, minimumQuantity, rule.HalfSpreadInTicks, rule.SkewInTicks, rule.MinimumEdgeInTicks, rule.MinimumAbsoluteDelta, rule.MaximumAbsoluteDelta, rule.ClientTier, rule.MaximumInventorySkewInTicks, rule.MaximumVegaSkewInTicks, rule.EventWideningInTicks));
        }

        return [.. lines];
    }
}

public sealed record ClientTierMessage(string ClientId, string Tier);

public sealed record AutoPricingRulesMessage(
    AutoPricingRuleMessage[] Rules,
    bool IsFromConfiguration,
    string? ChangedBy,
    long? ChangedAtUnixMilliseconds,
    ClientTierMessage[] ClientTiers)
{
    public static AutoPricingRulesMessage Of(AutoPricingRulesView view) =>
        new(
            [.. view.Rules.Select(AutoPricingRuleMessage.Of)],
            view.IsFromConfiguration,
            view.ChangedBy,
            view.ChangedAt?.ToUnixTimeMilliseconds(),
            [.. (view.ClientTiers ?? []).Select(line => new ClientTierMessage(line.ClientId, line.Tier))]);
}

public sealed record DeskQuotingMessage(
    bool IsHalted,
    long? HaltedAtUnixMilliseconds,
    string? HaltedBy,
    string? Reason,
    DeskExposureMessage[] Exposure,
    string NetVegaPerVolatilityPoint,
    string MaximumNetDollarDeltaPerUnderlying,
    string MaximumNetVegaPerVolatilityPoint,
    long? AbsenceHaltAtUnixMilliseconds = null,
    DeskHedgeMessage[]? Hedges = null,
    string WorstStressLoss = "0",
    string MaximumStressLoss = "0",
    DeskExpiryVegaMessage? LargestExpiryVega = null,
    string MaximumNetVegaPerExpiry = "0",
    DeskNearExpiryLossMessage? LargestNearExpiryLoss = null,
    string NearExpiryLossToWarnAt = "0",
    DeskLiftedHaltMessage[]? LiftedHalts = null,
    DeskLimitRaiseMessage[]? LimitRaises = null,
    AwaitedHedgeMessage[]? AwaitedHedges = null,
    string[]? PresentTraders = null,
    string? SignsAs = null)
{
    public static DeskQuotingMessage Of(DeskQuotingStatus status, string traderId, string signsAs) =>
        new(
            status.IsHalted,
            status.HaltedAt?.ToUnixTimeMilliseconds(),
            status.HaltedBy,
            status.Reason,
            [.. (status.Exposure ?? []).Select(underlying => new DeskExposureMessage(underlying.UnderlyingSymbol, Invariant(underlying.DollarDelta), Invariant(underlying.VegaPerVolatilityPoint)))],
            Invariant(status.NetVegaPerVolatilityPoint),
            Invariant(status.MaximumNetDollarDeltaPerUnderlying),
            Invariant(status.MaximumNetVegaPerVolatilityPoint),
            status.AbsenceHaltAt?.ToUnixTimeMilliseconds(),
            [.. (status.Hedges ?? []).Select(DeskHedgeMessage.Of)],
            Invariant(status.WorstStressLoss),
            Invariant(status.MaximumStressLoss),
            status.LargestExpiryVega is { } expiry
                ? new DeskExpiryVegaMessage(expiry.UnderlyingSymbol, DayOf(expiry.ExpiryDate), Invariant(expiry.VegaPerVolatilityPoint))
                : null,
            Invariant(status.MaximumNetVegaPerExpiry),
            status.LargestNearExpiryLoss is { } near ? new DeskNearExpiryLossMessage(near.UnderlyingSymbol, DayOf(near.ExpiryDate), Invariant(near.Loss)) : null,
            Invariant(status.NearExpiryLossToWarnAt),
            [.. (status.LiftedHalts ?? []).Select(DeskLiftedHaltMessage.Of)],
            [.. (status.LimitRaises ?? []).Select(raise => DeskLimitRaiseMessage.Of(raise, traderId))],
            [.. (status.AwaitedHedges ?? []).Select(AwaitedHedgeMessage.Of)],
            status.PresentTraders ?? [],
            signsAs);

    private static string DayOf(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private static string Invariant(decimal amount) => amount.ToString(CultureInfo.InvariantCulture);
}

public sealed record DeskLimitRaiseMessage(
    string RaiseId,
    string Limit,
    string UsualLimit,
    string RaisedTo,
    string Reason,
    string AskedBy,
    long AskedAtUnixMilliseconds,
    long EndsAtUnixMilliseconds,
    string? ApprovedBy,
    bool MayApprove)
{
    public static DeskLimitRaiseMessage Of(DeskLimitRaise raise, string traderId) =>
        new(
            raise.RaiseId.ToString(),
            raise.Limit,
            raise.UsualLimit.ToString(CultureInfo.InvariantCulture),
            raise.RaisedTo.ToString(CultureInfo.InvariantCulture),
            raise.Reason,
            raise.AskedBy,
            raise.AskedAt.ToUnixTimeMilliseconds(),
            raise.EndsAt.ToUnixTimeMilliseconds(),
            raise.ApprovedBy,
            raise.ApprovedBy is null && !string.Equals(raise.AskedById, traderId, StringComparison.Ordinal));
}

public sealed record DeskLiftedHaltMessage(long HaltedAtUnixMilliseconds, string HaltedBy, string Reason, long LiftedAtUnixMilliseconds, string LiftedBy)
{
    public static DeskLiftedHaltMessage Of(DeskLiftedHalt halt) =>
        new(halt.HaltedAt.ToUnixTimeMilliseconds(), halt.HaltedBy, halt.Reason, halt.LiftedAt.ToUnixTimeMilliseconds(), halt.LiftedBy);
}

public sealed record HedgeVenueShareMessage(string Venue, string Units, string Price, string Fees)
{
    public static HedgeVenueShareMessage Of(HedgeVenueShare share) =>
        new(share.Venue, share.Units.ToWire(), share.Price.ToWire(), share.Fees.ToWire());
}

public sealed record AwaitedHedgeMessage(string HedgeId, string UnderlyingSymbol, string Side, string Units)
{
    public static AwaitedHedgeMessage Of(AwaitedHedgeLine hedge) =>
        new(hedge.HedgeId.ToString(), hedge.UnderlyingSymbol, hedge.Side, hedge.Units.ToWire());
}

public sealed record HedgeChildOrderMessage(
    string Venue,
    string Units,
    string LimitPrice,
    long SentAtUnixMilliseconds,
    string State,
    string Filled,
    string Price,
    string? Rejection);

public sealed record HedgeRoutingMessage(string UnitsAsked, HedgeVenueShareMessage? BestVenue, string? SavedAgainstBestVenue, HedgeChildOrderMessage[] Orders)
{
    public static HedgeRoutingMessage Of(HedgeRoutingLine routing) =>
        new(
            routing.UnitsAsked.ToWire(),
            routing.BestVenue is { } best ? HedgeVenueShareMessage.Of(best) : null,
            routing.SavedAgainstBestVenue.ToWire(),
            [.. routing.Orders.Select(order => new HedgeChildOrderMessage(
                order.Venue,
                order.Units.ToWire(),
                order.LimitPrice.ToWire(),
                order.SentAt.ToUnixTimeMilliseconds(),
                order.State,
                order.Filled.ToWire(),
                order.Price.ToWire(),
                order.Rejection))]);
}

public sealed record DeskHedgeMessage(
    string HedgeId,
    string UnderlyingSymbol,
    string Side,
    string Units,
    string Price,
    string Venue,
    long ExecutedAtUnixMilliseconds,
    string DecidedBy,
    string Fees,
    HedgeVenueShareMessage[] Shares,
    HedgeRoutingMessage? Routing = null)
{
    public static DeskHedgeMessage Of(DeskHedgeLine hedge) =>
        new(
            hedge.HedgeId.ToString(),
            hedge.UnderlyingSymbol,
            hedge.Side,
            hedge.Units.ToString(CultureInfo.InvariantCulture),
            hedge.Price.ToString(CultureInfo.InvariantCulture),
            hedge.Venue,
            hedge.ExecutedAt.ToUnixTimeMilliseconds(),
            hedge.DecidedBy,
            hedge.Fees.ToString(CultureInfo.InvariantCulture),
            [.. (hedge.Shares ?? []).Select(HedgeVenueShareMessage.Of)],
            hedge.Routing is { } routing ? HedgeRoutingMessage.Of(routing) : null);
}

public sealed record HedgeOutcomeMessage(bool IsExecuted, string? Refusal, DeskHedgeMessage? Hedge)
{
    public static HedgeOutcomeMessage Of(HedgeOutcome outcome) =>
        new(outcome.IsExecuted, outcome.Refusal, outcome.Hedge is { } hedge ? DeskHedgeMessage.Of(hedge) : null);
}

public sealed record QuoteDecisionMessage(long AtUnixMilliseconds, string DecidedBy, string Kind, string Detail);

public sealed record QuoteAcceptanceMessage(bool IsAccepted, string? Rejection, string? TradeId, string? Price, string? AcceptableQuantity = null);

public static class QuoteStreamMessages
{
    public static string ToWire(this decimal amount) => amount.ToString(CultureInfo.InvariantCulture);

    public static string? ToWire(this decimal? amount) => amount?.ToWire();

    public static bool TryParseAmount(string? text, out decimal amount) =>
        decimal.TryParse(text, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out amount);

    public const string DeskAuthor = "desk";

    private static readonly HashSet<string> DecisionsTheClientSees =
        ["Requested", "Pulled", "Resumed", "Rejected", "HitRefused", "Traded", "Cancelled", "Expired"];

    public static QuoteStreamMessage ToClientMessage(this QuoteStreamView view, bool showsVenueQuotes)
    {
        var message = view.ToMessage();
        return message with
        {
            ScreenBid = showsVenueQuotes ? message.ScreenBid : null,
            ScreenAsk = showsVenueQuotes ? message.ScreenAsk : null,
            ScreenMidAtTrade = showsVenueQuotes ? message.ScreenMidAtTrade : null,
            SizeTicksOnBid = showsVenueQuotes ? message.SizeTicksOnBid : 0,
            SizeTicksOnAsk = showsVenueQuotes ? message.SizeTicksOnAsk : 0,
            Mode = "Automatic",
            Actions = view.ClientActions ?? [],
            HalfSpreadInTicks = 0,
            SkewInTicks = 0,
            TheoreticalValue = 0,
            Decisions =
            [
                .. message.Decisions
                    .Where(decision => DecisionsTheClientSees.Contains(decision.Kind))
                    .Select(decision => decision with { DecidedBy = decision.DecidedBy == view.ClientId ? decision.DecidedBy : DeskAuthor }),
            ],
        };
    }

    public static QuoteStreamMessage ToDeskMessage(this QuoteStreamView view) =>
        view.ToMessage() with
        {
            Actions = view.TraderActions ?? [],
            HandledBy = view.HandledBy,
            ManualLegQuotes = view.ManualLegQuotes is { } legQuotes ? [.. legQuotes.Select(quote => new LegQuoteMessage(quote.OptionId, quote.Bid.ToWire(), quote.Ask.ToWire()))] : null,
            LastLook = view.LastLook is { } lastLook ? LastLookMessageOf(lastLook) : null,
            DeskPricing = new DeskPricingMessage(
                view.VolatilityShift,
                [.. (view.PricedWith ?? []).Select(leg => new LegPricingMessage(
                    leg.OptionId.ToString(),
                    Finite(leg.TheoreticalValue),
                    Finite(leg.ModelVolatility),
                    Finite(leg.Vega),
                    Finite(leg.Forward),
                    Finite(leg.SpotPrice),
                    leg.ParametersVersion,
                    leg.VolatilitySource ?? "Parameters",
                    leg.CarrySource ?? "Parameters",
                    Finite(leg.MarketTheoreticalValue),
                    leg.DeskMarksVersion,
                    leg.ScreenBid.ToWire(),
                    leg.ScreenAsk.ToWire()))],
                view.DeskDollarDeltaIfClientBuys.ToString(CultureInfo.InvariantCulture),
                view.DeskVegaIfClientBuys.ToString(CultureInfo.InvariantCulture)),
        };

    private static LastLookMessage LastLookMessageOf(LastLookView lastLook) =>
        new(
            (long)lastLook.QuoteValidity.TotalMilliseconds,
            (long)lastLook.MarketDataTolerance.TotalMilliseconds,
            [
                .. lastLook.Hits.Select(hit => new LastLookHitMessage(
                    hit.At.ToUnixTimeMilliseconds(),
                    hit.Side,
                    hit.SeenVersion,
                    hit.SeenPrice.ToWire(),
                    hit.ServedVersion,
                    hit.ServedPrice.ToWire(),
                    hit.Outcome,
                    hit.ImprovementForTheClient.ToWire(),
                    hit.Refusal)),
            ]);

    private static double Finite(double value) => double.IsFinite(value) ? value : 0;

    public static QuoteStreamMessage ToMessage(this QuoteStreamView view) =>
        new(
            view.RequestId.ToString(),
            view.ClientId,
            view.OptionId.ToString(),
            view.UnderlyingSymbol,
            view.ExpiryDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            view.Strike.ToWire(),
            view.Right,
            view.Quantity.ToWire(),
            view.Status,
            view.Mode,
            view.HalfSpreadInTicks,
            view.SkewInTicks,
            view.Bid.ToWire(),
            view.Ask.ToWire(),
            view.QuoteVersion,
            view.ValidUntil?.ToUnixTimeMilliseconds(),
            double.IsFinite(view.TheoreticalValue) ? view.TheoreticalValue : 0,
            view.TickSize.ToWire(),
            view.ExpiresAt.ToUnixTimeMilliseconds(),
            view.TradeSide,
            view.TradePrice.ToWire(),
            view.SizeTicksOnBid,
            view.SizeTicksOnAsk,
            view.ScreenBid.ToWire(),
            view.ScreenAsk.ToWire(),
            view.RejectionReason,
            [.. view.Decisions.Select(decision => new QuoteDecisionMessage(decision.At.ToUnixTimeMilliseconds(), decision.DecidedBy, decision.Kind, decision.Detail))],
            view.StrategyName,
            [.. view.Legs.Select(leg => new StrategyLegMessage(leg.OptionId, leg.Strike.ToWire(), leg.Right, leg.Ratio, leg.Direction, leg.ExpiryDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)))],
            ClientName: view.ClientName,
            ScreenMidAtTrade: ScreenMidAtTradeOf(view).ToWire(),
            HedgesDelta: view.HedgesDelta,
            DeltaHedge: view.DeltaHedge is { } hedge ? new DeltaHedgeMessage(hedge.Side, hedge.Units.ToWire(), hedge.Price.ToWire()) : null);

    private static decimal? ScreenMidAtTradeOf(QuoteStreamView view) =>
        view.TradePrice is not null && view.PricedWith is [{ ScreenBid: { } bid, ScreenAsk: { } ask }] && view.Legs.Length <= 1
            ? (bid + ask) / 2
            : null;

    public static QuoteAcceptanceMessage ToMessage(this AcceptanceOutcome outcome) =>
        new(outcome.IsAccepted, outcome.Rejection, outcome.TradeId?.ToString(), outcome.Price.ToWire(), outcome.AcceptableQuantity.ToWire());
}
