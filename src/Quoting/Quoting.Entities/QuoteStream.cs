using System.Globalization;

namespace Quoting.Entities;

public enum QuoteStreamStatus
{
    Streaming,
    Pulled,
    Accepted,
    Cancelled,
    Expired,
    Rejected,
}

public enum AcceptanceRejection
{
    NotStreaming,
    NoPriceOnThatSide,
    StaleQuote,
    QuoteExpired,
    MarketDataStale,
    QuantityNotOffered,
}

public readonly record struct Acceptance(Trade? Trade, AcceptanceRejection? Rejection)
{
    public static Acceptance Rejected(AcceptanceRejection rejection) => new(null, rejection);

    public bool IsAccepted => Trade is not null;
}

public sealed class QuoteStream
{
    public const string Desk = "desk";
    public const int MaximumRejectionReasonLength = 200;
    public const int KeptDecisions = 100;
    public const int KeptLastLookHits = 20;
    private readonly List<StreamDecision> decisions = [];
    private readonly List<LastLookHit> lastLookHits = [];
    private readonly TimeSpan quoteValidity;
    private decimal? manualBid;
    private decimal? manualAsk;
    private Dictionary<Guid, LegQuote>? manualLegQuotes;
    private long lastPublishedVersion;
    private OptionPricingInputs lastInputs = new(double.NaN, 0, ScreenMarket.None);
    private Dictionary<Guid, OptionPricingInputs> lastLegInputs = [];
    private Dictionary<Guid, OptionPricingInputs> marketLegInputs = [];

    public const double MaximumVolatilityShift = 20;

    public static readonly TimeSpan DefaultMarketDataTolerance = TimeSpan.FromSeconds(10);

    private readonly TimeSpan marketDataTolerance;

    public QuoteStream(
        Guid requestId,
        string clientId,
        QuotedOption option,
        decimal quantity,
        DateTimeOffset requestedAt,
        TimeSpan streamLifetime,
        TimeSpan quoteValidity,
        TimeSpan? marketDataTolerance = null,
        bool hedgesDelta = false)
        : this(requestId, clientId, QuotedStrategy.OfOneOption(option), quantity, requestedAt, streamLifetime, quoteValidity, marketDataTolerance, hedgesDelta)
    {
    }

    public QuoteStream(
        Guid requestId,
        string clientId,
        QuotedStrategy strategy,
        decimal quantity,
        DateTimeOffset requestedAt,
        TimeSpan streamLifetime,
        TimeSpan quoteValidity,
        TimeSpan? marketDataTolerance = null,
        bool hedgesDelta = false)
    {
        if (quantity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(quantity), quantity, "A stream is requested for a positive quantity.");
        }

        RequestId = requestId;
        ClientId = clientId;
        Strategy = strategy;
        Quantity = quantity;
        RequestedAt = requestedAt;
        ExpiresAt = requestedAt + streamLifetime;
        HedgesDelta = hedgesDelta;
        this.quoteValidity = quoteValidity;
        this.marketDataTolerance = marketDataTolerance ?? DefaultMarketDataTolerance;
        Record(requestedAt, clientId, StreamDecisionKind.Requested, $"{DescriptionOf(strategy)} x {quantity.ToString(CultureInfo.InvariantCulture)}{(hedgesDelta ? " delta hedged" : "")}");
    }

    private QuoteStream(QuoteStreamSnapshot snapshot, TimeSpan quoteValidity, TimeSpan marketDataTolerance)
    {
        RequestId = snapshot.RequestId;
        ClientId = snapshot.ClientId;
        ClientName = snapshot.ClientName;
        ContractMultiplier = snapshot.ContractMultiplier;
        Strategy = snapshot.Legs.Count == 1 ? QuotedStrategy.OfOneOption(snapshot.Legs[0].Option) : QuotedStrategy.Of(snapshot.StrategyName, snapshot.Legs);
        Quantity = snapshot.Quantity;
        RequestedAt = snapshot.RequestedAt;
        ExpiresAt = snapshot.ExpiresAt;
        Status = snapshot.Status;
        Mode = snapshot.Mode;
        AutomaticPricing = snapshot.AutomaticPricing;
        manualBid = snapshot.ManualBid;
        manualAsk = snapshot.ManualAsk;
        manualLegQuotes = snapshot.ManualLegQuotes is { Count: > 0 } legQuotes ? legQuotes.ToDictionary(quote => quote.OptionId) : null;
        lastPublishedVersion = snapshot.LastPublishedVersion;
        Trade = snapshot.Trade;
        LegFills = snapshot.LegFills;
        RejectionReason = snapshot.RejectionReason;
        decisions.AddRange(snapshot.Decisions);
        lastLookHits.AddRange(snapshot.LastLookHits ?? []);
        VolatilityShift = snapshot.VolatilityShift;
        HedgesDelta = snapshot.HedgesDelta;
        this.quoteValidity = quoteValidity;
        this.marketDataTolerance = marketDataTolerance;
    }

    public static QuoteStream Restore(QuoteStreamSnapshot snapshot, TimeSpan quoteValidity, TimeSpan? marketDataTolerance = null) =>
        new(snapshot, quoteValidity, marketDataTolerance ?? DefaultMarketDataTolerance);

    public void RecordRestoration(DateTimeOffset now) =>
        Record(now, Desk, StreamDecisionKind.Restored, IsOpen ? "quoting again after an interruption" : "read back after an interruption");

    public QuoteStreamSnapshot Snapshot() =>
        new(
            RequestId,
            ClientId,
            Strategy.Name,
            Strategy.Legs,
            Quantity,
            RequestedAt,
            ExpiresAt,
            Status,
            Mode,
            AutomaticPricing,
            manualBid,
            manualAsk,
            lastPublishedVersion,
            Trade,
            LegFills,
            RejectionReason,
            [.. decisions],
            VolatilityShift,
            ClientName,
            HedgesDelta,
            ManualLegQuotes,
            [.. lastLookHits],
            ContractMultiplier);

    public Guid RequestId { get; }

    public string ClientId { get; }

    public string? ClientName { get; init; }

    public decimal ContractMultiplier { get; init; } = 1m;

    public QuotedStrategy Strategy { get; }

    public QuotedOption Option => Strategy.FirstOption;

    public IReadOnlyList<LegFill> LegFills { get; private set; } = [];

    public decimal Quantity { get; }

    public decimal QuantityTradedOrRequested => Trade?.Quantity ?? Quantity;

    public DateTimeOffset RequestedAt { get; }

    public DateTimeOffset ExpiresAt { get; }

    public QuoteStreamStatus Status { get; private set; } = QuoteStreamStatus.Streaming;

    public PricingMode Mode { get; private set; } = PricingMode.Automatic;

    public AutomaticPricing AutomaticPricing { get; private set; } = AutomaticPricing.Default;

    public double VolatilityShift { get; private set; }

    public ExecutableQuote? CurrentQuote { get; private set; }

    public Trade? Trade { get; private set; }

    public bool HedgesDelta { get; }

    public string? RejectionReason { get; private set; }

    public IReadOnlyList<StreamDecision> Decisions => decisions;

    public IReadOnlyList<LastLookHit> LastLookHits => lastLookHits;

    public TimeSpan QuoteValidity => quoteValidity;

    public TimeSpan MarketDataTolerance => marketDataTolerance;

    public bool IsPricedOnlyBy(string author) =>
        Mode == PricingMode.Automatic
        && !decisions.Any(decision =>
            decision.Kind is StreamDecisionKind.AutomaticPricingAdjusted or StreamDecisionKind.PricedManually or StreamDecisionKind.VolatilityShifted
            && decision.DecidedBy != author);

    public bool IsOpen => Status is QuoteStreamStatus.Streaming or QuoteStreamStatus.Pulled;

    public ExecutableQuote? Reprice(OptionPricingInputs inputs, DateTimeOffset now) =>
        Reprice(new Dictionary<Guid, OptionPricingInputs> { [Option.OptionId] = inputs }, now);

    public ExecutableQuote? Reprice(IReadOnlyDictionary<Guid, OptionPricingInputs> legInputs, DateTimeOffset now)
    {
        var shiftedLegInputs = ShiftedByTheDesk(legInputs);
        var inputs = Strategy.PackageInputs(shiftedLegInputs);
        if (ExpireIfOver(now) || !IsQuotable(inputs))
        {
            return null;
        }

        marketLegInputs = [with(legInputs)];
        lastInputs = inputs;
        lastLegInputs = shiftedLegInputs;
        return Status == QuoteStreamStatus.Streaming ? Publish(now) : null;
    }

    public ExecutableQuote? ShiftVolatility(double volatilityPoints, DateTimeOffset now, string decidedBy = Desk, IReadOnlyDictionary<Guid, OptionPricingInputs>? exactlyShiftedLegInputs = null)
    {
        if (!double.IsFinite(volatilityPoints) || Math.Abs(volatilityPoints) > MaximumVolatilityShift)
        {
            throw new ArgumentOutOfRangeException(nameof(volatilityPoints), volatilityPoints, "A volatility shift stays within 20 volatility points.");
        }

        if (ExpireIfOver(now) || !IsOpen || Math.Abs(volatilityPoints - VolatilityShift) < UnchangedVolatilityShift)
        {
            return null;
        }

        VolatilityShift = volatilityPoints;
        Record(now, decidedBy, StreamDecisionKind.VolatilityShifted, Invariant($"volatility {volatilityPoints:+0.0;-0.0;0.0} pts"));
        if (exactlyShiftedLegInputs is not null && exactlyShiftedLegInputs.Keys.All(marketLegInputs.ContainsKey))
        {
            marketLegInputs = [with(exactlyShiftedLegInputs)];
        }

        lastLegInputs = ShiftedByTheDesk(marketLegInputs);
        lastInputs = Strategy.PackageInputs(lastLegInputs);

        return RepublishIfStreaming(now);
    }

    private Dictionary<Guid, OptionPricingInputs> ShiftedByTheDesk(IReadOnlyDictionary<Guid, OptionPricingInputs> legInputs) =>
        legInputs.ToDictionary(entry => entry.Key, entry => entry.Value.ShiftedBy(VolatilityShift));

    private IReadOnlyList<LegPricingTrace> PricingTrace() =>
        [.. Strategy.Legs.Where(leg => lastLegInputs.ContainsKey(leg.Option.OptionId)).Select(leg => LegPricingTrace.Of(leg.Option.OptionId, lastLegInputs[leg.Option.OptionId]))];

    private bool IsQuotable(OptionPricingInputs inputs) =>
        Strategy.IsSingleOption ? inputs.IsQuotable : double.IsFinite(inputs.TheoreticalValue);

    public ExecutableQuote? AdjustAutomaticPricing(AutomaticPricing pricing, DateTimeOffset now, string decidedBy = Desk)
    {
        if (!pricing.IsValid)
        {
            throw new ArgumentOutOfRangeException(nameof(pricing), pricing, "The half spread is at least one tick and the skew at most 50 ticks.");
        }

        if (ExpireIfOver(now) || !IsOpen)
        {
            return null;
        }

        AutomaticPricing = pricing;
        Mode = PricingMode.Automatic;
        manualLegQuotes = null;
        Record(now, decidedBy, StreamDecisionKind.AutomaticPricingAdjusted, Invariant($"half spread {pricing.HalfSpreadInTicks} t, skew {pricing.SkewInTicks} t"));
        return RepublishIfStreaming(now);
    }

    public IReadOnlyList<LegQuote>? ManualLegQuotes =>
        manualLegQuotes is null ? null : [.. Strategy.Legs.Select(leg => manualLegQuotes[leg.Option.OptionId])];

    public ExecutableQuote? PriceByLeg(IReadOnlyList<LegQuote> legQuotes, DateTimeOffset now, string decidedBy = Desk)
    {
        if (Strategy.IsSingleOption)
        {
            throw new ArgumentException("A single option is priced with its own bid and ask, not by leg.");
        }

        var byOption = legQuotes.GroupBy(quote => quote.OptionId).ToDictionary(group => group.Key, group => group.Last());
        if (byOption.Count != Strategy.Legs.Count || Strategy.Legs.Any(leg => !byOption.ContainsKey(leg.Option.OptionId)))
        {
            throw new ArgumentException("A package priced by leg gives a bid and an ask to each of its legs, and to its legs only.");
        }

        if (byOption.Values.Any(quote => quote.Bid <= 0 || quote.Ask <= 0 || quote.Bid >= quote.Ask))
        {
            throw new ArgumentException("Each leg has positive prices and its bid below its ask.");
        }

        var (bid, ask) = Strategy.PackageQuoteOf(byOption);
        var quoted = PriceManually(bid, ask, now, decidedBy, $" by leg {string.Join(", ", Strategy.Legs.Select(leg => Invariant($"{byOption[leg.Option.OptionId].Bid}/{byOption[leg.Option.OptionId].Ask}")))}");
        if (Mode == PricingMode.Manual && manualBid == bid && manualAsk == ask)
        {
            manualLegQuotes = byOption;
        }

        return quoted;
    }

    public ExecutableQuote? PriceManually(decimal? bid, decimal? ask, DateTimeOffset now, string decidedBy = Desk) =>
        PriceManually(bid, ask, now, decidedBy, string.Empty);

    private ExecutableQuote? PriceManually(decimal? bid, decimal? ask, DateTimeOffset now, string decidedBy, string byLeg)
    {
        var crossed = bid is { } b && ask is { } a && b >= a;
        if (Strategy.IsSingleOption && (bid is <= 0 || ask is <= 0 || crossed))
        {
            throw new ArgumentException("A manual quote has positive prices and its bid below its ask.");
        }

        if (crossed)
        {
            throw new ArgumentException("A manual quote of a strategy has its bid below its ask.");
        }

        if (!Strategy.IsSingleOption && ((bid is { } packageBid && !Strategy.CanBeFilledAt(packageBid)) || (ask is { } packageAsk && !Strategy.CanBeFilledAt(packageAsk))))
        {
            throw new ArgumentException("A package whose legs all go one way is priced on that side of zero: no leg prices at or above zero add up to this price.");
        }

        if (ExpireIfOver(now) || !IsOpen)
        {
            return null;
        }

        if (!double.IsFinite(lastInputs.TheoreticalValue))
        {
            throw new ArgumentException("A manual quote needs the desk fair of the option to be known.");
        }

        if (OnTheWrongSideOfTheFair(bid, ask) is { } wrongSide)
        {
            throw new ArgumentException(Invariant($"A manual {wrongSide} cannot cross the desk fair of {lastInputs.TheoreticalValue:0.########}: a bid is at most the fair, an ask at least the fair."));
        }

        manualBid = bid;
        manualAsk = ask;
        manualLegQuotes = null;
        Mode = PricingMode.Manual;
        Record(now, decidedBy, StreamDecisionKind.PricedManually, Invariant($"bid {bid?.ToString(CultureInfo.InvariantCulture) ?? "-"} / ask {ask?.ToString(CultureInfo.InvariantCulture) ?? "-"}{byLeg}"));
        return RepublishIfStreaming(now);
    }

    public void Pull(DateTimeOffset now, string decidedBy = Desk)
    {
        if (ExpireIfOver(now) || Status != QuoteStreamStatus.Streaming)
        {
            return;
        }

        Status = QuoteStreamStatus.Pulled;
        CurrentQuote = null;
        Record(now, decidedBy, StreamDecisionKind.Pulled, string.Empty);
    }

    public ExecutableQuote? Resume(DateTimeOffset now, string decidedBy = Desk)
    {
        if (ExpireIfOver(now) || Status != QuoteStreamStatus.Pulled)
        {
            return null;
        }

        Status = QuoteStreamStatus.Streaming;
        Record(now, decidedBy, StreamDecisionKind.Resumed, string.Empty);
        return Publish(now);
    }

    public const string NotListedOnItsChain = "the option is not listed on its chain";

    public bool RejectUnlessListedAs(Guid optionId, ListedTerms? listed, DateTimeOffset now)
    {
        if (Strategy.Legs.FirstOrDefault(candidate => candidate.Option.OptionId == optionId) is not { } leg)
        {
            return false;
        }

        if (listed is not { } terms)
        {
            return Reject(NotListedOnItsChain, now);
        }

        return !terms.Describes(leg.Option) && Reject($"the option is listed as {terms}", now);
    }

    public bool Reject(string reason, DateTimeOffset now, string decidedBy = Desk)
    {
        var trimmedReason = reason.Trim();
        if (trimmedReason.Length is 0 or > MaximumRejectionReasonLength)
        {
            throw new ArgumentException($"A rejection gives its reason in at most {MaximumRejectionReasonLength} characters.", nameof(reason));
        }

        if (ExpireIfOver(now) || !IsOpen)
        {
            return false;
        }

        Status = QuoteStreamStatus.Rejected;
        RejectionReason = trimmedReason;
        CurrentQuote = null;
        Record(now, decidedBy, StreamDecisionKind.Rejected, trimmedReason);
        return true;
    }

    public Acceptance Accept(long quoteVersion, ClientSide side, Guid tradeId, DateTimeOffset now) =>
        Accept(quoteVersion, side, seenPrice: null, tradeId, now);

    public decimal QuantityStep => 1m / Pow10(Quantity.Scale);

    private static decimal Pow10(int exponent) => exponent == 0 ? 1m : 10m * Pow10(exponent - 1);

    public decimal? PartOf(decimal share)
    {
        var part = Math.Floor(Quantity * Math.Clamp(share, 0m, 1m) / QuantityStep) * QuantityStep;
        return part > 0 && part < Quantity ? part : null;
    }

    public bool Offers(decimal quantity) => quantity > 0 && quantity <= Quantity && quantity % QuantityStep == 0;

    public Acceptance Accept(long quoteVersion, ClientSide side, decimal? seenPrice, Guid tradeId, DateTimeOffset now, decimal? quantity = null)
    {
        var traded = quantity ?? Quantity;
        var rejection = Offers(traded) ? RefusalOf(quoteVersion, side, seenPrice, now) : AcceptanceRejection.QuantityNotOffered;
        if (rejection is { } refused)
        {
            if (refused != AcceptanceRejection.NotStreaming)
            {
                Record(now, ClientId, StreamDecisionKind.HitRefused, Invariant($"{side} v{quoteVersion}: {refused}"));
                RecordLastLook(new LastLookHit(now, side, quoteVersion, seenPrice, CurrentQuote?.Version, CurrentQuote?.PriceFor(side), refused));
            }

            return Acceptance.Rejected(refused);
        }

        var quote = CurrentQuote!.Value;
        var price = quote.PriceFor(side)!.Value;
        Status = QuoteStreamStatus.Accepted;
        Trade = new Trade(tradeId, RequestId, ClientId, Option, side, traded, price, quote.Version, now, quote.VolatilityShift, quote.PricedWith, DeltaHedgeOf(side, traded));
        LegFills = Mode == PricingMode.Manual && manualLegQuotes is { } legQuotes && price == (side == ClientSide.Buy ? manualAsk : manualBid)
            ? Strategy.FillAtLegQuotes(tradeId, side, traded, legQuotes)
            : Strategy.Allocate(tradeId, side, traded, price, lastLegInputs);
        CurrentQuote = null;
        Record(now, ClientId, StreamDecisionKind.Traded, Invariant($"{side} {traded} at {price} (v{quote.Version})"));
        RecordLastLook(new LastLookHit(now, side, quoteVersion, seenPrice, quote.Version, price, null));
        return new Acceptance(Trade, null);
    }

    private AcceptanceRejection? RefusalOf(long quoteVersion, ClientSide side, decimal? seenPrice, DateTimeOffset now)
    {
        if (ExpireIfOver(now) || Status != QuoteStreamStatus.Streaming || CurrentQuote is not { } quote)
        {
            return AcceptanceRejection.NotStreaming;
        }

        if (!IsMarketFreshAt(now))
        {
            CurrentQuote = null;
            return AcceptanceRejection.MarketDataStale;
        }

        if (quote.Version != quoteVersion && !IsNoWorseForTheClient(quote.PriceFor(side), side, seenPrice))
        {
            return AcceptanceRejection.StaleQuote;
        }

        if (now > quote.ValidUntil)
        {
            return AcceptanceRejection.QuoteExpired;
        }

        return quote.PriceFor(side) is null ? AcceptanceRejection.NoPriceOnThatSide : null;
    }

    private static bool IsNoWorseForTheClient(decimal? currentPrice, ClientSide side, decimal? seenPrice) =>
        currentPrice is { } current && seenPrice is { } seen && (side == ClientSide.Buy ? current <= seen : current >= seen);

    public void Cancel(DateTimeOffset now)
    {
        if (!ExpireIfOver(now) && IsOpen)
        {
            Status = QuoteStreamStatus.Cancelled;
            CurrentQuote = null;
            Record(now, ClientId, StreamDecisionKind.Cancelled, string.Empty);
        }
    }

    public bool ExpireIfOver(DateTimeOffset now)
    {
        if (IsOpen && now >= ExpiresAt)
        {
            Status = QuoteStreamStatus.Expired;
            CurrentQuote = null;
            Record(ExpiresAt, Desk, StreamDecisionKind.Expired, string.Empty);
        }

        return Status == QuoteStreamStatus.Expired;
    }

    private void Record(DateTimeOffset at, string decidedBy, StreamDecisionKind kind, string detail)
    {
        if (decisions.Count == KeptDecisions)
        {
            decisions.RemoveAt(1);
        }

        decisions.Add(new StreamDecision(at, decidedBy, kind, detail));
    }

    private void RecordLastLook(LastLookHit hit)
    {
        if (lastLookHits.Count == KeptLastLookHits)
        {
            lastLookHits.RemoveAt(0);
        }

        lastLookHits.Add(hit);
    }

    private static string Invariant(FormattableString text) => FormattableString.Invariant(text);

    private static string DescriptionOf(QuotedStrategy strategy)
    {
        var first = strategy.FirstOption;
        if (strategy.IsSingleOption)
        {
            return Invariant($"{first.UnderlyingSymbol} {first.ExpiryDate:yyyy-MM-dd} {first.Strike} {first.Right}");
        }

        var legs = string.Join(" ", strategy.Legs.Select(leg => LegDescription(leg, strategy.SpansSeveralExpiries)));
        return strategy.SpansSeveralExpiries
            ? Invariant($"{strategy.Name} {first.UnderlyingSymbol} {legs}")
            : Invariant($"{strategy.Name} {first.UnderlyingSymbol} {first.ExpiryDate:yyyy-MM-dd} {legs}");
    }

    public static AutomaticQuote AutomaticPrices(OptionPricingInputs inputs, AutomaticPricing pricing, decimal quantity, bool isPackage = false)
    {
        if (isPackage ? !double.IsFinite(inputs.TheoreticalValue) || inputs.TickSize is not > 0 : !inputs.IsQuotable)
        {
            return AutomaticQuote.Nothing;
        }

        var tickSize = inputs.TickSize;
        var value = decimal.Round((decimal)inputs.TheoreticalValue, 8);
        var center = TickGrid.Nearest(value + (pricing.SkewInTicks * tickSize), tickSize);
        var sizeTicksOnBid = SizeAdjustment.TicksFor(quantity, inputs.Screen.BidAmount);
        var sizeTicksOnAsk = SizeAdjustment.TicksFor(quantity, inputs.Screen.AskAmount);
        var bid = center - ((pricing.HalfSpreadInTicks + sizeTicksOnBid) * tickSize);
        var ask = center + ((pricing.HalfSpreadInTicks + sizeTicksOnAsk) * tickSize);
        if (sizeTicksOnBid == 0 && inputs.Screen.Bid is { } screenBid && TickGrid.Down(screenBid, tickSize) is var matchedBid && matchedBid > bid && matchedBid < value)
        {
            bid = matchedBid;
        }

        if (sizeTicksOnAsk == 0 && inputs.Screen.Ask is { } screenAsk && TickGrid.Up(screenAsk, tickSize) is var matchedAsk && matchedAsk < ask && matchedAsk > value)
        {
            ask = matchedAsk;
        }

        if (isPackage)
        {
            return new AutomaticQuote(bid, ask, sizeTicksOnBid, sizeTicksOnAsk);
        }

        decimal? executableBid = bid >= tickSize ? bid : null;
        return new AutomaticQuote(executableBid, Math.Max(ask, tickSize), sizeTicksOnBid, sizeTicksOnAsk);
    }

    public TradeExposure ExposureAt(decimal packagePrice) => ExposureAt(packagePrice, Quantity);

    public TradeExposure ExposureAt(decimal packagePrice, decimal quantity)
    {
        var legs = Strategy.Legs
            .Select(leg => (leg.Ratio, Inputs: lastLegInputs.TryGetValue(leg.Option.OptionId, out var inputs) ? inputs : lastInputs))
            .ToArray();
        var units = quantity * ContractMultiplier;
        return new TradeExposure(
            quantity * legs.Sum(leg => leg.Ratio),
            Math.Abs(packagePrice) * units,
            units * legs.Sum(leg => leg.Ratio * AmountOf(Math.Abs(leg.Inputs.TheoreticalValue))),
            units * legs.Sum(leg => leg.Ratio * AmountOf(leg.Inputs.Conditions.SpotPrice)),
            units * legs.Sum(leg => leg.Ratio * AmountOf(Math.Abs(leg.Inputs.Conditions.Vega) / 100)));
    }

    public IReadOnlyList<ChainGreeks> DeskGreeksOf(ClientSide side) => DeskGreeksOf(side, QuantityTradedOrRequested);

    public IReadOnlyList<ChainGreeks> DeskGreeksOf(ClientSide side, decimal quantity)
    {
        var options = DeskOptionGreeksOf(side, quantity);
        return DeltaHedgeOf(options) is { } hedge ? [.. options, hedge.DeskGreeks] : options;
    }

    public IReadOnlyList<ChainHoldings> DeskHoldingsOf(ClientSide side, decimal quantity)
    {
        var deskUnits = DeskUnitsOf(side, quantity);
        ChainHoldings[] options =
        [
            .. Strategy.Legs
                .GroupBy(leg => (leg.Option.UnderlyingSymbol, leg.Option.ExpiryDate))
                .Select(chain => new ChainHoldings(chain.Key.UnderlyingSymbol, chain.Key.ExpiryDate, [.. chain.Select(leg => new HeldUnits(leg.Option.OptionId, deskUnits * leg.Sign * leg.Ratio))])),
        ];
        return DeltaHedgeOf(side, quantity) is { } hedge ? [.. options, hedge.DeskHoldings] : options;
    }

    private decimal DeskUnitsOf(ClientSide side, decimal quantity) => (side == ClientSide.Buy ? -1 : 1) * quantity * ContractMultiplier;

    public PackageDeltaHedge? DeltaHedgeOf(ClientSide side, decimal quantity) => DeltaHedgeOf(DeskOptionGreeksOf(side, quantity));

    private PackageDeltaHedge? DeltaHedgeOf(IReadOnlyList<ChainGreeks> deskOptionGreeks) =>
        HedgesDelta
            ? PackageDeltaHedge.Cancelling(Strategy.FirstOption.UnderlyingSymbol, -deskOptionGreeks.Sum(chain => chain.DollarDelta), SpotOfTheUnderlying())
            : null;

    private double SpotOfTheUnderlying() =>
        (lastLegInputs.TryGetValue(Strategy.FirstOption.OptionId, out var inputs) ? inputs : lastInputs).Conditions.SpotPrice;

    private IReadOnlyList<ChainGreeks> DeskOptionGreeksOf(ClientSide side, decimal quantity)
    {
        var deskUnits = DeskUnitsOf(side, quantity);
        return
        [
            .. Strategy.Legs
                .Select(leg => (leg, Inputs: lastLegInputs.TryGetValue(leg.Option.OptionId, out var inputs) ? inputs : lastInputs))
                .GroupBy(entry => (entry.leg.Option.UnderlyingSymbol, entry.leg.Option.ExpiryDate))
                .Select(chain => new ChainGreeks(
                    chain.Key.UnderlyingSymbol,
                    chain.Key.ExpiryDate,
                    chain.Sum(entry => deskUnits * entry.leg.Sign * entry.leg.Ratio * AmountOf(entry.Inputs.Conditions.Delta * entry.Inputs.Conditions.SpotPrice)),
                    chain.Sum(entry => deskUnits * entry.leg.Sign * entry.leg.Ratio * AmountOf(entry.Inputs.Conditions.Vega / 100)))),
        ];
    }

    private static decimal AmountOf(double value) => double.IsFinite(value) ? decimal.Round((decimal)value, 8) : 0m;

    private const double UnchangedVolatilityShift = 1e-9;

    public const string VolatilityFromTheCalibration = "Parameters";
    public const double CalibratedVolatilityUncertaintyInPoints = 5;

    public int UncalibratedVolatilityTicks()
    {
        if (lastInputs.TickSize is not > 0)
        {
            return 0;
        }

        var uncertainValue = Strategy.Legs
            .Where(leg => lastLegInputs.TryGetValue(leg.Option.OptionId, out var inputs) && inputs.Conditions.VolatilitySource == VolatilityFromTheCalibration && double.IsFinite(inputs.Conditions.Vega))
            .Sum(leg => leg.Ratio * Math.Abs(lastLegInputs[leg.Option.OptionId].Conditions.Vega) * CalibratedVolatilityUncertaintyInPoints / 100);
        return (int)Math.Ceiling(decimal.Round((decimal)uncertainValue, 8) / lastInputs.TickSize);
    }

    private ExecutableQuote? RepublishIfStreaming(DateTimeOffset now) =>
        !ExpireIfOver(now) && Status == QuoteStreamStatus.Streaming ? Publish(now) : null;

    public bool IsMarketFreshAt(DateTimeOffset now) => marketLegInputs.Values.All(inputs => inputs.IsFreshAt(now, marketDataTolerance));

    private static string LegDescription(StrategyLeg leg, bool namesItsExpiry)
    {
        var sign = leg.Direction == ClientSide.Buy ? "+" : "-";
        return namesItsExpiry
            ? Invariant($"{sign}{leg.Ratio} {leg.Option.ExpiryDate:yyyy-MM-dd} {leg.Option.Strike} {leg.Option.Right}")
            : Invariant($"{sign}{leg.Ratio} {leg.Option.Strike} {leg.Option.Right}");
    }

    private string? OnTheWrongSideOfTheFair(decimal? bid, decimal? ask)
    {
        if (bid is { } b && (double)b > lastInputs.TheoreticalValue)
        {
            return "bid";
        }

        return ask is { } a && (double)a < lastInputs.TheoreticalValue ? "ask" : null;
    }

    private AutomaticQuote ManualPricesOnTheRightSideOfTheFair() =>
        new(
            manualBid is { } bid && (double)bid <= lastInputs.TheoreticalValue ? bid : null,
            manualAsk is { } ask && (double)ask >= lastInputs.TheoreticalValue ? ask : null,
            0,
            0);

    private ExecutableQuote? Publish(DateTimeOffset now)
    {
        if (!IsMarketFreshAt(now))
        {
            CurrentQuote = null;
            return null;
        }

        var priced = Mode == PricingMode.Manual
            ? ManualPricesOnTheRightSideOfTheFair()
            : AutomaticPrices(lastInputs, AutomaticPricing with { HalfSpreadInTicks = (AutomaticPricing.HalfSpreadInTicks * Strategy.Legs.Sum(leg => leg.Ratio)) + UncalibratedVolatilityTicks() }, Quantity, isPackage: !Strategy.IsSingleOption);
        var quote = priced with
        {
            Bid = priced.Bid is { } bid && Strategy.CanBeFilledAt(bid) ? bid : null,
            Ask = priced.Ask is { } ask && Strategy.CanBeFilledAt(ask) ? ask : null,
        };
        if (quote.Bid is null && quote.Ask is null)
        {
            CurrentQuote = null;
            return null;
        }

        if (CurrentQuote is { } current && current.Bid == quote.Bid && current.Ask == quote.Ask)
        {
            if (now < current.ValidUntil - (quoteValidity / 2))
            {
                return null;
            }

            CurrentQuote = current with
            {
                ValidUntil = now + quoteValidity,
                SizeTicksOnBid = quote.SizeTicksOnBid,
                SizeTicksOnAsk = quote.SizeTicksOnAsk,
                VolatilityShift = VolatilityShift,
                PricedWith = PricingTrace(),
            };
            return CurrentQuote;
        }

        CurrentQuote = new ExecutableQuote(
            quote.Bid,
            quote.Ask,
            Quantity,
            ++lastPublishedVersion,
            now,
            now + quoteValidity,
            quote.SizeTicksOnBid,
            quote.SizeTicksOnAsk,
            VolatilityShift,
            PricingTrace());
        return CurrentQuote;
    }
}
