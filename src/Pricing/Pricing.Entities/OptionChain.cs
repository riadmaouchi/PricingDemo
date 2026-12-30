namespace Pricing.Entities;

public sealed class OptionChain
{
    public static readonly TimeOnly DefaultExpiryCutoff = new(8, 0);

    private readonly Guid[] optionIds;
    private readonly double[] strikes;
    private readonly OptionRight[] rights;
    private readonly PremiumTickSchedule?[] tickSchedules;
    private readonly IReadOnlyList<VenueTradingTerms>?[] venueTerms;

    public OptionChain(OptionChainKey key, IReadOnlyList<ListedOption> listedOptions, TimeOnly expiryCutoff)
        : this(key, listedOptions, new DateTimeOffset(key.ExpiryDate.ToDateTime(expiryCutoff), TimeSpan.Zero))
    {
    }

    public OptionChain(OptionChainKey key, IReadOnlyList<ListedOption> listedOptions, DateTimeOffset expiresAt)
    {
        Key = key;
        ExpiresAt = expiresAt;
        optionIds = new Guid[listedOptions.Count];
        strikes = new double[listedOptions.Count];
        rights = new OptionRight[listedOptions.Count];
        tickSchedules = new PremiumTickSchedule?[listedOptions.Count];
        venueTerms = new IReadOnlyList<VenueTradingTerms>?[listedOptions.Count];
        for (var index = 0; index < listedOptions.Count; index++)
        {
            optionIds[index] = listedOptions[index].OptionId;
            strikes[index] = listedOptions[index].Strike;
            rights[index] = listedOptions[index].Right;
            tickSchedules[index] = listedOptions[index].Ticks;
            venueTerms[index] = listedOptions[index].VenueTerms;
        }
    }

    public OptionChainKey Key { get; }

    public DateTimeOffset ExpiresAt { get; }

    public int Count => optionIds.Length;

    public ReadOnlySpan<Guid> OptionIds => optionIds;

    public ReadOnlySpan<double> Strikes => strikes;

    public ReadOnlySpan<OptionRight> Rights => rights;

    public IReadOnlyList<VenueTradingTerms> VenueTermsOf(int index) => venueTerms[index] ?? [];

    public bool HasExpiredAt(DateTimeOffset valuationTime) => valuationTime >= ExpiresAt;

    public void DeskFairValuesInto(
        UnderlyingMarket market,
        DateTimeOffset valuationTime,
        DeskVolatilityMarks marks,
        ReadOnlySpan<OptionValuation> marketValuations,
        ReadOnlySpan<double> marketVolatilities,
        Span<double> fairValues,
        Span<double> deskVolatilities)
    {
        var count = Math.Min(strikes.Length, Math.Min(marketValuations.Length, marketVolatilities.Length));
        if (marks.IsNeutral)
        {
            for (var index = 0; index < count; index++)
            {
                fairValues[index] = marketValuations[index].TheoreticalValue;
                deskVolatilities[index] = marketVolatilities[index];
            }

            return;
        }

        var slice = ExpirySlice.ForTimeToExpiry(market, YearFraction.Actual365Fixed(valuationTime, ExpiresAt));
        for (var index = 0; index < count; index++)
        {
            var volatility = marks.VolatilityOf(marketVolatilities[index], Math.Log(strikes[index] / slice.Forward));
            deskVolatilities[index] = volatility;
            fairValues[index] = BlackScholesModel.Value(slice.WithVolatility(volatility), rights[index], strikes[index]).TheoreticalValue;
        }
    }

    public double ValueAtVolatility(UnderlyingMarket market, double yearsToExpiry, int index, double volatility) =>
        ValuationAtVolatility(market, yearsToExpiry, index, volatility).TheoreticalValue;

    public OptionValuation ValuationAtVolatility(UnderlyingMarket market, double yearsToExpiry, int index, double volatility)
    {
        var slice = ExpirySlice.ForTimeToExpiry(market, yearsToExpiry);
        return BlackScholesModel.Value(slice.WithVolatility(Math.Max(volatility, DeskVolatilityMarks.LowestDeskVolatility)), rights[index], strikes[index]);
    }

    public static bool IsOutOfTheMoney(OptionRight right, double strike, double forward) =>
        right == OptionRight.Call ? strike >= forward : strike < forward;

    public int IndexOf(Guid optionId) => Array.IndexOf(optionIds, optionId);

    public void RevalueInto(UnderlyingMarket market, DateTimeOffset valuationTime, Span<OptionValuation> destination) =>
        RevalueInto(market, valuationTime, smile: null, destination, []);

    public void RevalueInto(
        UnderlyingMarket market,
        DateTimeOffset valuationTime,
        VolatilitySmile? smile,
        Span<OptionValuation> destination,
        Span<double> modelVolatilities)
    {
        if (destination.Length < optionIds.Length)
        {
            throw new ArgumentException($"Destination must hold at least {optionIds.Length} valuations.", nameof(destination));
        }

        var slice = ExpirySlice.ForTimeToExpiry(market, YearFraction.Actual365Fixed(valuationTime, ExpiresAt));
        var chainStrikes = strikes.AsSpan();
        var chainRights = rights.AsSpan();
        var recordsVolatilities = modelVolatilities.Length >= chainStrikes.Length;
        for (var index = 0; index < chainStrikes.Length; index++)
        {
            var smileVolatility = smile?.VolatilityFromNeighboursAt(chainStrikes[index]) ?? double.NaN;
            var volatility = smileVolatility > 0 ? smileVolatility : market.Volatility;
            if (recordsVolatilities)
            {
                modelVolatilities[index] = volatility;
            }

            destination[index] = volatility.CompareTo(market.Volatility) == 0
                ? BlackScholesModel.Value(in slice, chainRights[index], chainStrikes[index])
                : BlackScholesModel.Value(slice.WithVolatility(volatility), chainRights[index], chainStrikes[index]);
        }
    }

    public double ForwardOf(UnderlyingMarket market, DateTimeOffset valuationTime) =>
        ExpirySlice.ForTimeToExpiry(market, YearFraction.Actual365Fixed(valuationTime, ExpiresAt)).Forward;

    public double YearsToExpiryAt(DateTimeOffset valuationTime) => Math.Max(YearFraction.Actual365Fixed(valuationTime, ExpiresAt), 0);

    public int SmileObservationsInto(
        double forward,
        ReadOnlySpan<OptionMarketQuote> quotes,
        ReadOnlySpan<OptionImpliedVolatilities> impliedVolatilities,
        Span<SmileObservation> destination,
        Span<OptionImpliedVolatilities> quotedSpreads = default)
    {
        var count = 0;
        for (var index = 0; index < optionIds.Length; index++)
        {
            var isOutOfTheMoney = IsOutOfTheMoney(rights[index], strikes[index], forward);
            var implied = impliedVolatilities[index];
            if (!isOutOfTheMoney || !(quotes[index].MidPrice > 0) || !(implied.Mid > 0))
            {
                continue;
            }

            var weight = SmileWeightOf(implied);
            if (weight > 0)
            {
                if (!quotedSpreads.IsEmpty)
                {
                    quotedSpreads[count] = implied;
                }

                destination[count++] = new SmileObservation(strikes[index], implied.Mid, weight);
            }
        }

        return count;
    }

    private static double SmileWeightOf(OptionImpliedVolatilities implied)
    {
        var spreadInVolatility = implied.Ask > 0 && implied.Bid > 0 ? implied.Ask - implied.Bid : double.NaN;
        return spreadInVolatility > 0 ? 1 / Math.Max(spreadInVolatility, 0.005) : 0;
    }

    public void ImplyVolatilitiesInto(
        UnderlyingMarket market,
        DateTimeOffset valuationTime,
        ReadOnlySpan<OptionMarketQuote> quotes,
        Span<OptionImpliedVolatilities> destination)
    {
        if (quotes.Length < optionIds.Length || destination.Length < optionIds.Length)
        {
            throw new ArgumentException($"Quotes and destination must hold at least {optionIds.Length} options.", nameof(destination));
        }

        var yearsToExpiry = Math.Max(YearFraction.Actual365Fixed(valuationTime, ExpiresAt), 0);
        for (var index = 0; index < optionIds.Length; index++)
        {
            var quote = quotes[index];
            if (!quote.IsQuoted)
            {
                destination[index] = OptionImpliedVolatilities.Unknown;
                continue;
            }

            var previous = destination[index];
            destination[index] = new OptionImpliedVolatilities(
                ImpliedVolatility.Solve(market, rights[index], strikes[index], yearsToExpiry, quote.BidPrice, previous.Bid),
                ImpliedVolatility.Solve(market, rights[index], strikes[index], yearsToExpiry, quote.MidPrice, previous.Mid),
                ImpliedVolatility.Solve(market, rights[index], strikes[index], yearsToExpiry, quote.AskPrice, previous.Ask));
        }
    }

    public void TickSizesInto(
        double spot,
        ReadOnlySpan<OptionValuation> valuations,
        ReadOnlySpan<OptionMarketQuote> quotes,
        Span<double> destination)
    {
        var conversionSpot = PremiumTickSchedule.ConversionSpotOf(spot);
        for (var index = 0; index < optionIds.Length; index++)
        {
            var referencePrice = quotes[index].MidPrice is > 0 and var mid ? mid : valuations[index].TheoreticalValue;
            destination[index] = tickSchedules[index]?.TickSizeInDollarsAt(referencePrice, spot, conversionSpot) ?? double.NaN;
        }
    }
}
