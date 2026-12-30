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

public sealed class QuoteStream
{
    public const string Desk = "desk";
    public const int MaximumRejectionReasonLength = 200;
    private readonly RequestDecisions decisions = new();
    private readonly TimeSpan quoteValidity;
    private decimal? manualBid;
    private decimal? manualAsk;
    private Dictionary<Guid, LegQuote>? manualLegQuotes;
    private long lastPublishedVersion;
    private PackageMarket market;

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
        market = PackageMarket.UnknownFor(strategy);
        Quantity = quantity;
        RequestedAt = requestedAt;
        ExpiresAt = requestedAt + streamLifetime;
        HedgesDelta = hedgesDelta;
        this.quoteValidity = quoteValidity;
        this.marketDataTolerance = marketDataTolerance ?? DefaultMarketDataTolerance;
        decisions.Record(requestedAt, clientId, StreamDecisionKind.Requested, $"{strategy.Describe()} x {quantity.ToString(CultureInfo.InvariantCulture)}{(hedgesDelta ? " delta hedged" : "")}");
    }

    private QuoteStream(QuoteStreamSnapshot snapshot, TimeSpan quoteValidity, TimeSpan marketDataTolerance)
    {
        RequestId = snapshot.RequestId;
        ClientId = snapshot.ClientId;
        ClientName = snapshot.ClientName;
        ContractMultiplier = snapshot.ContractMultiplier;
        Strategy = snapshot.Legs.Count == 1 ? QuotedStrategy.OfOneOption(snapshot.Legs[0].Option) : QuotedStrategy.Of(snapshot.StrategyName, snapshot.Legs);
        market = PackageMarket.UnknownFor(Strategy);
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
        decisions = new RequestDecisions(snapshot.Decisions, snapshot.LastLookHits ?? []);
        VolatilityShift = snapshot.VolatilityShift;
        LastShownPrices = snapshot.LastShownPrices;
        HandledBy = snapshot.HandledBy;
        HedgesDelta = snapshot.HedgesDelta;
        this.quoteValidity = quoteValidity;
        this.marketDataTolerance = marketDataTolerance;
    }

    public static QuoteStream Restore(QuoteStreamSnapshot snapshot, TimeSpan quoteValidity, TimeSpan? marketDataTolerance = null) =>
        new(snapshot, quoteValidity, marketDataTolerance ?? DefaultMarketDataTolerance);

    public void RecordRestoration(DateTimeOffset now) =>
        decisions.Record(now, Desk, StreamDecisionKind.Restored, IsOpen ? "quoting again after an interruption" : "read back after an interruption");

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
            [.. decisions.Taken],
            VolatilityShift,
            ClientName,
            HedgesDelta,
            ManualLegQuotes,
            [.. decisions.LastLooks],
            ContractMultiplier,
            LastShownPrices,
            HandledBy);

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

    public ShownPrices? LastShownPrices { get; private set; }

    public Trade? Trade { get; private set; }

    public bool HedgesDelta { get; }

    public string? RejectionReason { get; private set; }

    public string? HandledBy { get; private set; }

    public IReadOnlyList<StreamDecision> Decisions => decisions.Taken;

    public IReadOnlyList<LastLookHit> LastLookHits => decisions.LastLooks;

    public TimeSpan QuoteValidity => quoteValidity;

    public TimeSpan MarketDataTolerance => marketDataTolerance;

    public bool IsPricedOnlyBy(string author) =>
        Mode == PricingMode.Automatic
        && !decisions.Taken.Any(decision =>
            decision.Kind is StreamDecisionKind.AutomaticPricingAdjusted or StreamDecisionKind.PricedManually or StreamDecisionKind.VolatilityShifted
            && decision.DecidedBy != author);

    public bool IsOpen => Status is QuoteStreamStatus.Streaming or QuoteStreamStatus.Pulled;

    public ExecutableQuote? Reprice(OptionPricingInputs inputs, DateTimeOffset now) =>
        Reprice(new Dictionary<Guid, OptionPricingInputs> { [Option.OptionId] = inputs }, now);

    public ExecutableQuote? Reprice(IReadOnlyDictionary<Guid, OptionPricingInputs> legInputs, DateTimeOffset now)
    {
        var latest = PackageMarket.Of(Strategy, legInputs, VolatilityShift);
        if (ExpireIfOver(now) || !latest.IsQuotable)
        {
            return null;
        }

        market = latest;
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
        decisions.Record(now, decidedBy, StreamDecisionKind.VolatilityShifted, Invariant($"volatility {volatilityPoints:+0.0;-0.0;0.0} pts"));
        market = market.ShiftedBy(volatilityPoints, exactlyShiftedLegInputs);
        return RepublishIfStreaming(now);
    }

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
        decisions.Record(now, decidedBy, StreamDecisionKind.AutomaticPricingAdjusted, Invariant($"half spread {pricing.HalfSpreadInTicks} t, skew {pricing.SkewInTicks} t"));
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

        if (!double.IsFinite(market.Package.TheoreticalValue))
        {
            throw new ArgumentException("A manual quote needs the desk fair of the option to be known.");
        }

        if (OnTheWrongSideOfTheFair(bid, ask) is { } wrongSide)
        {
            throw new ArgumentException(Invariant($"A manual {wrongSide} cannot cross the desk fair of {market.Package.TheoreticalValue:0.########}: a bid is at most the fair, an ask at least the fair."));
        }

        manualBid = bid;
        manualAsk = ask;
        manualLegQuotes = null;
        Mode = PricingMode.Manual;
        decisions.Record(now, decidedBy, StreamDecisionKind.PricedManually, Invariant($"bid {bid?.ToString(CultureInfo.InvariantCulture) ?? "-"} / ask {ask?.ToString(CultureInfo.InvariantCulture) ?? "-"}{byLeg}"));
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
        decisions.Record(now, decidedBy, StreamDecisionKind.Pulled, string.Empty);
    }

    public ExecutableQuote? Resume(DateTimeOffset now, string decidedBy = Desk)
    {
        if (ExpireIfOver(now) || Status != QuoteStreamStatus.Pulled)
        {
            return null;
        }

        Status = QuoteStreamStatus.Streaming;
        decisions.Record(now, decidedBy, StreamDecisionKind.Resumed, string.Empty);
        return Publish(now);
    }

    public bool Assign(string? trader, DateTimeOffset now, string decidedBy)
    {
        var handler = string.IsNullOrWhiteSpace(trader) ? null : trader;
        if (ExpireIfOver(now) || !IsOpen || handler == HandledBy)
        {
            return false;
        }

        HandledBy = handler;
        if (handler is null)
        {
            decisions.Record(now, decidedBy, StreamDecisionKind.Released, string.Empty);
        }
        else if (handler == decidedBy)
        {
            decisions.Record(now, decidedBy, StreamDecisionKind.TakenOn, string.Empty);
        }
        else
        {
            decisions.Record(now, decidedBy, StreamDecisionKind.HandedOver, handler);
        }

        return true;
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
        decisions.Record(now, decidedBy, StreamDecisionKind.Rejected, trimmedReason);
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
                decisions.Record(now, ClientId, StreamDecisionKind.HitRefused, Invariant($"{side} v{quoteVersion}: {refused}"));
                decisions.RecordLastLook(new LastLookHit(now, side, quoteVersion, seenPrice, CurrentQuote?.Version, CurrentQuote?.PriceFor(side), refused));
            }

            return Acceptance.Rejected(refused);
        }

        var quote = CurrentQuote!.Value;
        var price = quote.PriceFor(side)!.Value;
        Status = QuoteStreamStatus.Accepted;
        Trade = new Trade(tradeId, RequestId, ClientId, Option, side, traded, price, quote.Version, now, quote.VolatilityShift, quote.PricedWith, DeltaHedgeOf(side, traded));
        LegFills = Mode == PricingMode.Manual && manualLegQuotes is { } legQuotes && price == (side == ClientSide.Buy ? manualAsk : manualBid)
            ? Strategy.FillAtLegQuotes(tradeId, side, traded, legQuotes)
            : Strategy.Allocate(tradeId, side, traded, price, market.LegInputs);
        CurrentQuote = null;
        decisions.Record(now, ClientId, StreamDecisionKind.Traded, Invariant($"{side} {traded} at {price} (v{quote.Version})"));
        decisions.RecordLastLook(new LastLookHit(now, side, quoteVersion, seenPrice, quote.Version, price, null));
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
            decisions.Record(now, ClientId, StreamDecisionKind.Cancelled, string.Empty);
        }
    }

    public bool ExpireIfOver(DateTimeOffset now)
    {
        if (IsOpen && now >= ExpiresAt)
        {
            Status = QuoteStreamStatus.Expired;
            CurrentQuote = null;
            decisions.Record(ExpiresAt, Desk, StreamDecisionKind.Expired, string.Empty);
        }

        return Status == QuoteStreamStatus.Expired;
    }

    private static string Invariant(FormattableString text) => FormattableString.Invariant(text);

    public TradeExposure ExposureAt(decimal packagePrice) => ExposureAt(packagePrice, Quantity);

    public TradeExposure ExposureAt(decimal packagePrice, decimal quantity) => Risk.ExposureAt(packagePrice, quantity);

    public IReadOnlyList<ChainGreeks> DeskGreeksOf(ClientSide side) => DeskGreeksOf(side, QuantityTradedOrRequested);

    public IReadOnlyList<ChainGreeks> DeskGreeksOf(ClientSide side, decimal quantity) => Risk.DeskGreeksOf(side, quantity);

    public IReadOnlyList<ChainHoldings> DeskHoldingsOf(ClientSide side, decimal quantity) => Risk.DeskHoldingsOf(side, quantity);

    public PackageDeltaHedge? DeltaHedgeOf(ClientSide side, decimal quantity) => Risk.DeltaHedgeOf(side, quantity);

    private PackageRisk Risk => new(Strategy, market, ContractMultiplier, HedgesDelta);

    private const double UnchangedVolatilityShift = 1e-9;

    public int UncalibratedVolatilityTicks() => market.UncalibratedVolatilityTicks();

    private ExecutableQuote? RepublishIfStreaming(DateTimeOffset now) =>
        !ExpireIfOver(now) && Status == QuoteStreamStatus.Streaming ? Publish(now) : null;

    public bool IsMarketFreshAt(DateTimeOffset now) => market.IsFreshAt(now, marketDataTolerance);

    private string? OnTheWrongSideOfTheFair(decimal? bid, decimal? ask)
    {
        if (bid is { } b && (double)b > market.Package.TheoreticalValue)
        {
            return "bid";
        }

        return ask is { } a && (double)a < market.Package.TheoreticalValue ? "ask" : null;
    }

    private AutomaticQuote ManualPricesOnTheRightSideOfTheFair() =>
        new(
            manualBid is { } bid && (double)bid <= market.Package.TheoreticalValue ? bid : null,
            manualAsk is { } ask && (double)ask >= market.Package.TheoreticalValue ? ask : null,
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
            : (AutomaticPricing with { HalfSpreadInTicks = (AutomaticPricing.HalfSpreadInTicks * Strategy.Legs.Sum(leg => leg.Ratio)) + UncalibratedVolatilityTicks() }).PricesFor(market.Package, Quantity, isPackage: !Strategy.IsSingleOption);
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
                PricedWith = market.Trace(),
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
            market.Trace());
        LastShownPrices = new ShownPrices(quote.Bid, quote.Ask, now);
        return CurrentQuote;
    }
}
