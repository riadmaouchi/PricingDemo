using Pricing.Entities;

namespace Pricing.UseCases;

public sealed class OptionChainPricingSheet
{
    public static readonly TimeSpan DefaultVenueQuoteStalenessThreshold = TimeSpan.FromMinutes(2);

    private readonly OptionValuation[] valuations;
    private readonly OptionMarketQuote[] marketQuotes;
    private readonly OptionMarketQuote[] pricingMarketQuotes;
    private readonly OptionImpliedVolatilities[] impliedVolatilities;
    private readonly double[] tickSizes;
    private readonly double[] modelVolatilities;
    private readonly double[] deskFairValues;
    private FuturesCarry? smoothedFuturesCarry;
    private DateTimeOffset smoothedFuturesCarryAt;
    private readonly double[] deskVolatilities;
    private readonly SmileObservation[] smileObservations;
    private readonly Dictionary<(double Strike, OptionRight Right), int> optionIndexByTerms;
    private readonly Dictionary<string, VenueOptionQuote[]> quotesByVenue = [with(StringComparer.Ordinal)];
    private readonly Dictionary<string, DateTimeOffset> quotedAtByVenue = [with(StringComparer.Ordinal)];
    private readonly Dictionary<string, VenueForwardQuote> forwardsByVenue = [with(StringComparer.Ordinal)];
    private readonly TimeSpan spotStalenessThreshold;
    private readonly TimeSpan venueQuoteStalenessThreshold;
    private long sequence;
    private VolatilitySmile? previousSmile;
    private int latestObservedCount;
    private readonly OptionImpliedVolatilities[] smileSpreads;

    public OptionChainPricingSheet(OptionChain chain, UnderlyingPricingParameters? pricingParameters, TimeSpan spotStalenessThreshold, TimeSpan? venueQuoteStalenessThreshold = null)
    {
        Chain = chain;
        PricingParameters = pricingParameters;
        this.spotStalenessThreshold = spotStalenessThreshold;
        this.venueQuoteStalenessThreshold = venueQuoteStalenessThreshold ?? DefaultVenueQuoteStalenessThreshold;
        valuations = new OptionValuation[chain.Count];
        marketQuotes = new OptionMarketQuote[chain.Count];
        pricingMarketQuotes = new OptionMarketQuote[chain.Count];
        impliedVolatilities = new OptionImpliedVolatilities[chain.Count];
        tickSizes = new double[chain.Count];
        modelVolatilities = new double[chain.Count];
        deskFairValues = new double[chain.Count];
        deskVolatilities = new double[chain.Count];
        smileObservations = new SmileObservation[chain.Count];
        smileSpreads = new OptionImpliedVolatilities[chain.Count];
        marketQuotes.AsSpan().Fill(OptionMarketQuote.Missing);
        pricingMarketQuotes.AsSpan().Fill(OptionMarketQuote.Missing);
        impliedVolatilities.AsSpan().Fill(OptionImpliedVolatilities.Unknown);
        optionIndexByTerms = [with(chain.Count)];
        for (var index = 0; index < chain.Count; index++)
        {
            optionIndexByTerms[(chain.Strikes[index], chain.Rights[index])] = index;
        }
    }

    public OptionChain Chain { get; }

    public UnderlyingPricingParameters? PricingParameters { get; private set; }

    public SpotQuote? LatestSpot { get; private set; }

    public OptionChainTheoreticalValues? LatestTheoreticalValues { get; private set; }

    public bool CanBeValued => LatestSpot is not null && PricingParameters is not null;

    public ReadOnlySpan<OptionValuation> LatestValuations => LatestTheoreticalValues is null ? [] : valuations;

    public ReadOnlySpan<OptionMarketQuote> LatestMarketQuotes => marketQuotes;

    public ReadOnlySpan<OptionMarketQuote> LatestPricingMarketQuotes => pricingMarketQuotes;

    public ReadOnlySpan<OptionImpliedVolatilities> LatestImpliedVolatilities => impliedVolatilities;

    public ReadOnlySpan<double> LatestTickSizes => tickSizes;

    public ReadOnlySpan<double> LatestModelVolatilities => modelVolatilities;

    public ReadOnlySpan<double> LatestDeskFairValues => LatestTheoreticalValues is null ? [] : deskFairValues;

    public ReadOnlySpan<double> LatestDeskVolatilities => LatestTheoreticalValues is null ? [] : deskVolatilities;

    public DeskVolatilityMarks DeskMarks { get; private set; }

    public long DeskMarksVersion { get; private set; }

    public bool ApplyDeskMarks(DeskVolatilityMarks marks, long version)
    {
        if (version <= DeskMarksVersion || !marks.IsValid)
        {
            return false;
        }

        DeskMarks = marks;
        DeskMarksVersion = version;
        return true;
    }

    public VolatilitySmile? LatestSmile { get; private set; }

    public ReadOnlySpan<SmileObservation> LatestSmileObservations => LatestSmile is null ? [] : smileObservations.AsSpan(0, latestObservedCount);

    public ReadOnlySpan<OptionImpliedVolatilities> LatestSmileSpreads => LatestSmile is null ? [] : smileSpreads.AsSpan(0, latestObservedCount);

    public MarketCarry? LatestCarry { get; private set; }

    public double LatestForward { get; private set; } = double.NaN;

    public UnderlyingMarket? LatestMarket { get; private set; }

    public double LatestYearsToExpiry { get; private set; }

    public IReadOnlyDictionary<string, VenueOptionQuote[]> QuotesByVenue => quotesByVenue;

    public DateTimeOffset VenueQuotedAt(string venue) => quotedAtByVenue.GetValueOrDefault(venue, DateTimeOffset.MinValue);

    public bool IsQuotedByTheMarket { get; private set; }

    public IReadOnlyDictionary<string, VenueForwardQuote> ForwardsByVenue => forwardsByVenue;

    public FuturesCarry? LatestFuturesCarry { get; private set; }

    public bool QuoteMarket(string venue, DateTimeOffset quotedAt, IReadOnlyList<VenueOptionQuote> venueQuotes, VenueForwardQuote? forward = null)
    {
        if (quotedAt < VenueQuotedAt(venue))
        {
            return false;
        }

        if (forward is { IsUsable: true } usableForward)
        {
            forwardsByVenue[venue] = usableForward;
        }

        quotedAtByVenue[venue] = quotedAt;
        quotesByVenue[venue] = [.. venueQuotes];
        MergeVenueQuotes();
        return true;
    }

    public bool ForgetSilentVenues(DateTimeOffset now)
    {
        var silentVenues = quotedAtByVenue.Where(venue => now - venue.Value > venueQuoteStalenessThreshold).Select(venue => venue.Key).ToArray();
        foreach (var venue in silentVenues)
        {
            quotesByVenue.Remove(venue);
            quotedAtByVenue.Remove(venue);
            forwardsByVenue.Remove(venue);
        }

        if (silentVenues.Length > 0)
        {
            MergeVenueQuotes();
        }

        return silentVenues.Length > 0;
    }

    private void MergeVenueQuotes()
    {
        marketQuotes.AsSpan().Fill(OptionMarketQuote.Missing);
        pricingMarketQuotes.AsSpan().Fill(OptionMarketQuote.Missing);
        IsQuotedByTheMarket = false;
        foreach (var quotes in quotesByVenue.Values)
        {
            foreach (var venueQuote in quotes)
            {
                if (optionIndexByTerms.TryGetValue((venueQuote.Strike, venueQuote.Right), out var index))
                {
                    marketQuotes[index] = marketQuotes[index].BestWith(venueQuote.Quote);
                    IsQuotedByTheMarket |= marketQuotes[index].IsQuoted;
                    if (venueQuote.Quote.Spread < pricingMarketQuotes[index].Spread)
                    {
                        pricingMarketQuotes[index] = venueQuote.Quote;
                    }
                }
            }
        }

        for (var index = 0; index < marketQuotes.Length; index++)
        {
            pricingMarketQuotes[index] = UncrossedForPricing(marketQuotes[index], pricingMarketQuotes[index]);
        }
    }

    public static OptionMarketQuote UncrossedForPricing(OptionMarketQuote merged, OptionMarketQuote tightestTwoWayVenueOrMissing) =>
        merged.IsCrossed
            ? tightestTwoWayVenueOrMissing with
            {
                MarkImpliedVolatility = tightestTwoWayVenueOrMissing.MarkImpliedVolatility > 0 ? tightestTwoWayVenueOrMissing.MarkImpliedVolatility : merged.MarkImpliedVolatility,
            }
            : merged;

    public void QuoteSpot(SpotQuote spot)
    {
        if (LatestSpot is { } current && current.QuotedAt > spot.QuotedAt)
        {
            return;
        }

        LatestSpot = spot;
    }

    public void ApplyPricingParameters(UnderlyingPricingParameters pricingParameters)
    {
        if (PricingParameters is { } current && current.Version >= pricingParameters.Version)
        {
            return;
        }

        PricingParameters = pricingParameters;
    }

    public string? LatestVolatilitySource
    {
        get
        {
            if (PricingParameters is not { } parameters || LatestMarket is null)
            {
                return null;
            }

            if (LatestSmile is not null)
            {
                return ChainPricingInputs.FromTheSmile;
            }

            return parameters.ForcesVolatility ? ChainPricingInputs.ForcedByTheDesk : ChainPricingInputs.FromTheParameters;
        }
    }

    public string? LatestCarrySource
    {
        get
        {
            if (PricingParameters is not { } parameters || LatestMarket is null)
            {
                return null;
            }

            if (LatestCarry is not null)
            {
                return ChainPricingInputs.FromPutCallParity;
            }

            if (LatestFuturesCarry is not null)
            {
                return ChainPricingInputs.FromFutures;
            }

            return parameters.ForcesCarry ? ChainPricingInputs.ForcedByTheDesk : ChainPricingInputs.FromTheParameters;
        }
    }

    public ChainPricingInputs? DescribePricingInputs()
    {
        if (LatestTheoreticalValues is null || PricingParameters is not { } parameters || LatestMarket is not { } market)
        {
            return null;
        }

        return new ChainPricingInputs(
            parameters,
            market.Spot,
            LatestYearsToExpiry,
            LatestForward,
            LatestVolatilitySource ?? ChainPricingInputs.FromTheParameters,
            LatestSmile is null ? 0 : latestObservedCount,
            LatestSmile?.VolatilityAt(LatestForward) ?? parameters.Volatility,
            LatestCarrySource ?? ChainPricingInputs.FromTheParameters,
            LatestCarry?.PairedStrikes ?? 0,
            market.RiskFreeRate,
            market.DividendYield,
            Math.Exp(-market.RiskFreeRate * LatestYearsToExpiry),
            LatestFuturesCarry?.Venues ?? 0);
    }

    public OptionRouting? RouteAt(DateTimeOffset now, Guid optionId, bool isToBuy, decimal quantity)
    {
        var index = Chain.OptionIds.IndexOf(optionId);
        if (index < 0 || LatestSpot is not { } spot || now - spot.QuotedAt > spotStalenessThreshold || Chain.HasExpiredAt(now))
        {
            return null;
        }

        var terms = Chain.VenueTermsOf(index).ToLookup(venue => venue.Venue, StringComparer.Ordinal);
        OptionVenueOffer[] offers =
        [
            .. quotesByVenue
                .Where(venue => terms.Contains(venue.Key) && now - VenueQuotedAt(venue.Key) <= venueQuoteStalenessThreshold)
                .SelectMany(venue => venue.Value
                    .Where(quoted => quoted.Strike.CompareTo(Chain.Strikes[index]) == 0 && quoted.Right == Chain.Rights[index])
                    .Select(quoted => OfferOf(venue.Key, quoted.Quote, isToBuy, spot.Price, [.. terms[venue.Key]]))),
        ];
        return new OptionRouting(OptionRoute.CheapestFor(isToBuy, quantity, offers), OptionRoute.BestSingleVenueFor(isToBuy, quantity, offers));
    }

    private static OptionVenueOffer OfferOf(string venue, OptionMarketQuote quote, bool isToBuy, double spotPrice, VenueTradingTerms[] terms)
    {
        var price = isToBuy ? quote.AskPrice : quote.BidPrice;
        return new OptionVenueOffer(
            venue,
            price,
            isToBuy ? quote.AskAmount : quote.BidAmount,
            terms.Max(listing => listing.QuantityStep),
            [.. terms.Select(listing => listing.PremiumCurrency).Distinct(StringComparer.Ordinal)],
            VenueTakerFee.Of(venue).InDollars(spotPrice, price));
    }

    public ChainOpportunities OpportunitiesAt(DateTimeOffset now, double edgeThresholdInTicks, IReadOnlyList<string> venueNames)
    {
        if (LatestTheoreticalValues is not { } values || now - values.Spot.QuotedAt > spotStalenessThreshold || Chain.HasExpiredAt(now))
        {
            return ChainOpportunities.None;
        }

        var edges = new List<EdgeOpportunity>();
        var crossedMarkets = new List<CrossedOpportunity>();
        for (var index = 0; index < Chain.Count; index++)
        {
            var (optionId, strike, right) = (Chain.OptionIds[index], Chain.Strikes[index], Chain.Rights[index]);
            if (CrossedMarket.Of(marketQuotes[index], values.Spot.Price, TakerFeeOf) is { NetInDollars: > 0 } crossed)
            {
                crossedMarkets.Add(new CrossedOpportunity(optionId, strike, right, crossed));
            }

            if (OptionChain.IsOutOfTheMoney(right, strike, LatestForward)
                && OptionEdge.BestOf(marketQuotes[index], deskFairValues[index], tickSizes[index]) is { } edge
                && edge.ReachesThreshold(edgeThresholdInTicks))
            {
                edges.Add(new EdgeOpportunity(optionId, strike, right, deskFairValues[index], edge));
            }
        }

        return new ChainOpportunities(
            [.. edges.OrderByDescending(opportunity => opportunity.Edge.InTicks).Take(ChainOpportunities.MostOfEachKind)],
            [.. crossedMarkets.OrderByDescending(opportunity => opportunity.Market.NetInDollars).Take(ChainOpportunities.MostOfEachKind)]);

        VenueTakerFee TakerFeeOf(int venue) => VenueTakerFee.Of(venueNames.ElementAtOrDefault(venue));
    }

    public double? ValueWithVolatilityShift(Guid optionId, double shiftInVolatilityPoints) => ValueAfterMove(optionId, 0, shiftInVolatilityPoints);

    public double? ValueAfterMove(Guid optionId, double spotMoveInPercent, double volatilityMoveInPoints)
    {
        var index = Chain.IndexOf(optionId);
        if (LatestTheoreticalValues is null || LatestMarket is not { } market || index < 0 || !double.IsFinite(deskVolatilities[index]))
        {
            return null;
        }

        var movedMarket = market with { Spot = market.Spot * (1 + (spotMoveInPercent / 100)) };
        return Chain.ValueAtVolatility(movedMarket, LatestYearsToExpiry, index, deskVolatilities[index] + (volatilityMoveInPoints / 100));
    }

    public OptionValuation? ValuationAtVolatility(Guid optionId, double volatility)
    {
        var index = Chain.IndexOf(optionId);
        return LatestTheoreticalValues is null || LatestMarket is not { } market || index < 0
            ? null
            : Chain.ValuationAtVolatility(market, LatestYearsToExpiry, index, volatility);
    }

    public OptionChainTheoreticalValues? Revalue(DateTimeOffset valuationTime)
    {
        ForgetSilentVenues(valuationTime);
        if (LatestSpot is not { } spot || PricingParameters is not { } parameters)
        {
            return null;
        }

        var market = new UnderlyingMarket(spot.Price, parameters.Volatility, parameters.RiskFreeRate, parameters.DividendYield);
        LatestSmile = null;
        LatestCarry = null;
        LatestFuturesCarry = null;
        if (IsQuotedByTheMarket && !parameters.ForcesCarry)
        {
            LatestCarry = MarketCarry.ImpliedByPutCallParity(Chain.Strikes, Chain.Rights, pricingMarketQuotes, spot.Price, Chain.YearsToExpiryAt(valuationTime), parameters.RiskFreeRate);
            market = LatestCarry?.Apply(market, Chain.YearsToExpiryAt(valuationTime)) ?? market;
        }

        if (LatestCarry is null && !parameters.ForcesCarry)
        {
            LatestFuturesCarry = FuturesCarry.Of(forwardsByVenue.Values, Chain.YearsToExpiryAt(valuationTime))?.SmoothedAfter(smoothedFuturesCarry, valuationTime - smoothedFuturesCarryAt);
            market = LatestFuturesCarry?.Apply(market) ?? market;
        }

        if (IsQuotedByTheMarket)
        {
            Chain.ImplyVolatilitiesInto(market, valuationTime, pricingMarketQuotes, impliedVolatilities);
            if (!parameters.ForcesVolatility)
            {
                var forward = Chain.ForwardOf(market, valuationTime);
                var observed = Chain.SmileObservationsInto(forward, pricingMarketQuotes, impliedVolatilities, smileObservations, smileSpreads);
                latestObservedCount = observed;
                LatestSmile = SmileCalibration.Fit(smileObservations.AsSpan(0, observed), forward, Chain.YearsToExpiryAt(valuationTime), previousSmile);
                previousSmile = LatestSmile ?? previousSmile;
            }
        }

        Chain.RevalueInto(market, valuationTime, LatestSmile, valuations, modelVolatilities);
        Chain.DeskFairValuesInto(market, valuationTime, DeskMarks, valuations, modelVolatilities, deskFairValues, deskVolatilities);
        smoothedFuturesCarry = LatestFuturesCarry;
        smoothedFuturesCarryAt = valuationTime;
        LatestForward = Chain.ForwardOf(market, valuationTime);
        LatestMarket = market;
        LatestYearsToExpiry = Chain.YearsToExpiryAt(valuationTime);

        Chain.TickSizesInto(spot.Price, valuations, marketQuotes, tickSizes);
        LatestTheoreticalValues = new OptionChainTheoreticalValues(
            Chain.Key,
            ++sequence,
            valuationTime,
            spot,
            parameters.Version,
            valuationTime - spot.QuotedAt > spotStalenessThreshold,
            Chain.HasExpiredAt(valuationTime));
        return LatestTheoreticalValues;
    }
}
