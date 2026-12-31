using Pricing.Contracts;
using Quoting.Adapters;
using Quoting.Contracts;
using Quoting.Entities;

namespace Quoting.Grains;

public static class QuoteStreamMapping
{
    public static QuotedStrategy ToQuotedStrategy(this StreamRequest request)
    {
        if (request.Legs is not { Length: > 1 } legs)
        {
            return QuotedStrategy.OfOneOption(request.ToQuotedOption());
        }

        const string requestParameter = nameof(request);
        return QuotedStrategy.Of(
            request.StrategyName ?? "Strategy",
            [
                .. legs.Select(leg => new StrategyLeg(
                    new QuotedOption(leg.OptionId, request.UnderlyingSymbol.Trim().ToUpperInvariant(), leg.ExpiryDate ?? request.ExpiryDate, leg.Strike, RightOf(leg.Right)),
                    leg.Ratio,
                    TryParseSide(leg.Direction, out var direction) ? direction : throw new ArgumentException($"Leg direction {leg.Direction} is neither Buy nor Sell.", requestParameter))),
            ]);
    }

    private static QuotedRight RightOf(string right) =>
        string.Equals(right, nameof(QuotedRight.Put), StringComparison.OrdinalIgnoreCase) ? QuotedRight.Put : QuotedRight.Call;

    public static QuotedOption ToQuotedOption(this StreamRequest request) =>
        new(
            request.OptionId,
            request.UnderlyingSymbol.Trim().ToUpperInvariant(),
            request.ExpiryDate,
            request.Strike,
            string.Equals(request.Right, nameof(QuotedRight.Put), StringComparison.OrdinalIgnoreCase) ? QuotedRight.Put : QuotedRight.Call);

    public static ChainGreeks ToEntity(DeskChainGreeks greeks) => new(greeks.UnderlyingSymbol, greeks.ExpiryDate, greeks.DollarDelta, greeks.VegaPerVolatilityPoint);

    public static IReadOnlyList<HeldUnits>? ToHeldUnits(DeskChainGreeks chain) =>
        chain.HeldUnits is { } held ? [.. held.Select(unit => new HeldUnits(unit.InstrumentId, unit.Units))] : null;

    public static DeskChainGreeks ToContract(ChainGreeks greeks, IReadOnlyList<HeldUnits>? heldUnits) =>
        ToContract(greeks) with { HeldUnits = heldUnits is null ? null : [.. heldUnits.Select(unit => new DeskHeldUnits(unit.InstrumentId, unit.Units))] };

    public static DeskChainGreeks[] DeskTradeOf(QuoteStream stream, ClientSide side, decimal quantity, IReadOnlyDictionary<Guid, double[]>? changesPerUnit = null) =>
        [.. stream.DeskGreeksOf(side, quantity).Zip(stream.DeskHoldingsOf(side, quantity), (greeks, holdings) => WithChanges(ToContract(greeks, holdings.Units), changesPerUnit))];

    private static DeskChainGreeks WithChanges(DeskChainGreeks chain, IReadOnlyDictionary<Guid, double[]>? changesPerUnit) =>
        chain with { HeldUnits = [.. (chain.HeldUnits ?? []).Select(unit => unit with { ChangesAfterEachMove = changesPerUnit?.GetValueOrDefault(unit.InstrumentId) })] };

    public static readonly MarketMoveLine[] StressMoves = [.. StressGrid.Default.ListMoves().Select(move => new MarketMoveLine(move.SpotMoveInPercent, move.VolatilityMoveInPoints))];

    public static HedgeFlow ToEntity(HedgeFlowLine line) => new(line.UnderlyingSymbol, line.QuarterOfAnHour, line.Units, line.DollarsPaid, line.Fees);

    public static HedgeFlowLine ToContract(HedgeFlow flow) => new(flow.UnderlyingSymbol, flow.QuarterOfAnHour, flow.Units, flow.DollarsPaid, flow.Fees);

    public static HistoricalLosses ToLosses(ValueAtRisk measured, IReadOnlyList<DateOnly> days) =>
        new(
            measured.Days,
            days[0],
            days[^1],
            measured.At95Percent,
            measured.At99Percent,
            measured.ExpectedShortfall,
            [.. measured.WorstDays.Select(day => new DayOfLossLine(day.Day, day.ProfitAndLoss))]);

    public static ReplayedCrises ToReplayedCrises(IEnumerable<string> underlyings, IReadOnlyList<CrisisProfitAndLoss> replayed) =>
        new([.. underlyings], [.. replayed.Select(crisis => new CrisisLine(crisis.Crisis.Name, crisis.Crisis.FirstDay, crisis.Crisis.LastDay, crisis.ProfitAndLoss))]);

    public static BookRiskLine ToContract(BookRisk risk) => new(risk.WorstLoss, risk.ResultOfAMoveOnceHedged);

    public static StressedChain ToStressedChain(DeskChainGreeks chain) => new(ToEntity(chain), ToHeldUnits(chain));

    public static AutoPricingRule ToEntity(AutoPricingRuleLine line) =>
        new(string.IsNullOrWhiteSpace(line.UnderlyingSymbol) ? null : line.UnderlyingSymbol.Trim(), line.MinimumQuantity, line.HalfSpreadInTicks, line.SkewInTicks, line.MinimumEdgeInTicks, line.MinimumAbsoluteDelta, line.MaximumAbsoluteDelta, string.IsNullOrWhiteSpace(line.ClientTier) ? null : line.ClientTier.Trim(), line.MaximumInventorySkewInTicks, line.MaximumVegaSkewInTicks, line.EventWideningInTicks);

    public static VenueShare ToShare(HedgeVenueShare share) => new(share.Venue, share.Units, share.Price, share.Fees);

    public static HedgeChildOrderLine ToLine(ChildOrder order) =>
        new(order.Venue, order.Units, order.LimitPrice, order.SentAt, order.State.ToString(), order.Filled, order.Price, order.Rejection);

    public static HedgeVenueShare ToLine(VenueShare share) => new(share.Venue, share.Units, decimal.Round(share.Price, 8), decimal.Round(share.Fees, 8));

    public static AutoPricingRuleLine ToLine(AutoPricingRule rule) =>
        new(rule.UnderlyingSymbol, rule.MinimumQuantity, rule.HalfSpreadInTicks, rule.SkewInTicks, rule.MinimumEdgeInTicks, rule.MinimumAbsoluteDelta, rule.MaximumAbsoluteDelta, rule.ClientTier, rule.MaximumInventorySkewInTicks, rule.MaximumVegaSkewInTicks, rule.EventWideningInTicks);

    public static string? TierOf(this AutoPricingRulesView view, string clientId) =>
        view.ClientTiers?.FirstOrDefault(line => line.ClientId == clientId)?.Tier;

    public static AutoPricingRules ToEntity(AutoPricingRulesView view) => new([.. view.Rules.Select(ToEntity)]);

    public static DeskChainGreeks ToContract(ChainGreeks greeks) => new(greeks.UnderlyingSymbol, greeks.ExpiryDate, greeks.DollarDelta, greeks.VegaPerVolatilityPoint);

    public static OptionPricingInputs ToPricingInputs(this OptionTheoreticalValueLine line, OptionChainTheoreticalValuesUpdate? update = null) =>
        PricingInputsOfTheoreticalValues.ToPricingInputs(line, update);

    private static LegPricingView ToView(this LegPricingTrace trace) =>
        new(
            trace.OptionId,
            trace.TheoreticalValue,
            trace.ModelVolatility,
            trace.Vega,
            trace.Forward,
            trace.SpotPrice,
            trace.ParametersVersion,
            trace.VolatilitySource,
            trace.CarrySource,
            trace.MarketTheoreticalValue,
            trace.DeskMarksVersion,
            trace.ScreenBid,
            trace.ScreenAsk);

    public static QuoteStreamView ToView(this QuoteStream stream, OptionPricingInputs inputs) =>
        ViewOf(stream, inputs).WithActions(isDeskHalted: false);

    private static QuoteStreamView ViewOf(QuoteStream stream, OptionPricingInputs inputs) =>
        new(
            stream.RequestId,
            stream.ClientId,
            stream.Option.OptionId,
            stream.Option.UnderlyingSymbol,
            stream.Option.ExpiryDate,
            stream.Option.Strike,
            stream.Option.Right.ToString(),
            stream.QuantityTradedOrRequested,
            stream.Status.ToString(),
            stream.Mode.ToString(),
            stream.AutomaticPricing.HalfSpreadInTicks,
            stream.AutomaticPricing.SkewInTicks,
            stream.CurrentQuote?.Bid,
            stream.CurrentQuote?.Ask,
            stream.CurrentQuote?.Version ?? 0,
            stream.CurrentQuote?.ValidUntil,
            inputs.TheoreticalValue,
            inputs.TickSize,
            stream.ExpiresAt,
            stream.Trade?.Side.ToString(),
            stream.Trade?.Price,
            stream.CurrentQuote?.SizeTicksOnBid ?? 0,
            stream.CurrentQuote?.SizeTicksOnAsk ?? 0,
            inputs.Screen.Bid,
            inputs.Screen.Ask,
            stream.RejectionReason,
            [.. stream.Decisions.Select(decision => new QuoteStreamDecision(decision.At, decision.DecidedBy, decision.Kind.ToString(), decision.Detail))],
            stream.Strategy.Name,
            [.. stream.Strategy.Legs.Select(leg => new StrategyLegRequest(leg.Option.OptionId, leg.Option.Strike, leg.Option.Right.ToString(), leg.Ratio, leg.Direction.ToString(), leg.Option.ExpiryDate))],
            stream.VolatilityShift,
            (stream.CurrentQuote?.PricedWith ?? stream.Trade?.PricedWith) is { } trace ? [.. trace.Select(leg => leg.ToView())] : null,
            stream.DeskGreeksOf(ClientSide.Buy).Sum(chain => chain.DollarDelta),
            stream.DeskGreeksOf(ClientSide.Buy).Sum(chain => chain.VegaPerVolatilityPoint),
            stream.ClientName,
            stream.HedgesDelta,
            stream.Trade?.DeltaHedge is { } hedge ? new DeltaHedgeView(hedge.Side.ToString(), hedge.Units, hedge.Price) : null,
            stream.ManualLegQuotes is { } legQuotes ? [.. legQuotes.Select(quote => new LegQuoteLine(quote.OptionId, quote.Bid, quote.Ask))] : null,
            stream.LastLookOf(),
            HandledBy: stream.HandledBy,
            TradeId: stream.Trade?.TradeId);

    public static LastLookView LastLookOf(this QuoteStream stream) =>
        new(
            stream.QuoteValidity,
            stream.MarketDataTolerance,
            [
                .. stream.LastLookHits.Select(hit => new LastLookHitLine(
                    hit.At,
                    hit.Side.ToString(),
                    hit.SeenVersion,
                    hit.SeenPrice,
                    hit.ServedVersion,
                    hit.ServedPrice,
                    hit.Outcome.ToString(),
                    hit.ImprovementForTheClient,
                    hit.Refusal?.ToString())),
            ]);

    public static TradeExecuted ToEvent(this Trade trade, LegFill fill) =>
        new(
            fill.LegTradeId,
            trade.RequestId,
            trade.ClientId,
            fill.Option.OptionId,
            fill.Option.UnderlyingSymbol,
            fill.Option.ExpiryDate,
            fill.Option.Strike,
            fill.Option.Right.ToString(),
            fill.Side.ToString(),
            fill.Quantity,
            fill.Price,
            trade.QuoteVersion,
            trade.ExecutedAt);

    public static QuoteRequestSettled ToSettledEvent(this QuoteStreamSnapshot request, DateTimeOffset settledAt, IReadOnlyList<MarkOutPoint>? markOuts = null) =>
        new(
            request.RequestId,
            request.ClientId,
            request.StrategyName,
            [
                .. request.Legs.Select(leg => new SettledRequestLeg(
                    leg.Option.OptionId,
                    leg.Option.UnderlyingSymbol,
                    leg.Option.ExpiryDate,
                    leg.Option.Strike,
                    leg.Option.Right.ToString(),
                    leg.Ratio,
                    leg.Direction.ToString())),
            ],
            request.Trade?.Quantity ?? request.Quantity,
            request.RequestedAt,
            settledAt,
            request.Status.ToString(),
            request.Trade?.TradeId,
            request.Trade?.Side.ToString(),
            request.Trade?.Price,
            request.RejectionReason,
            [.. request.Decisions.Select(decision => new SettledRequestDecision(decision.At, decision.DecidedBy, decision.Kind.ToString(), decision.Detail))],
            [.. (markOuts ?? []).Select(point => new SettledMarkOut(point.HorizonInMilliseconds, point.PackageMid, point.DeskMarkOutPerPackage, point.ReadAt))],
            request.Trade?.ScreenMidOf(request.Legs),
            request.Trade?.DeskDollarDeltaPerPackageOf(request.Legs),
            request.LastShownPrices?.Bid,
            request.LastShownPrices?.Ask);

    public static ListedTerms ToListedTerms(this OptionTheoreticalValueLine line) =>
        new(line.Right == OptionRightCode.Put ? QuotedRight.Put : QuotedRight.Call, line.Strike);

    public static bool TryParseSide(string side, out ClientSide clientSide) =>
        Enum.TryParse(side, ignoreCase: true, out clientSide) && Enum.IsDefined(clientSide);
}
