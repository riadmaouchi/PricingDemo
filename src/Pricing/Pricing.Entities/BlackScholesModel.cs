namespace Pricing.Entities;

public static class BlackScholesModel
{
    public static OptionValuation Value(UnderlyingMarket market, OptionRight right, double strike, double yearsToExpiry) =>
        Value(ExpirySlice.ForTimeToExpiry(market, yearsToExpiry), right, strike);

    public static OptionValuation Value(in ExpirySlice slice, OptionRight right, double strike)
    {
        if (slice.IsExpired)
        {
            return ValueAtExpiry(slice.Market.Spot, right, strike);
        }

        var market = slice.Market;
        var d1 = (Math.Log(market.Spot / strike) + slice.DriftTimesYears) / slice.VolatilityTimesSquareRootOfYears;
        var d2 = d1 - slice.VolatilityTimesSquareRootOfYears;
        var densityAtD1 = StandardNormalDistribution.Density(d1);
        var discountedStrike = strike * slice.RateDiscountFactor;
        var gamma = slice.DividendDiscountFactor * densityAtD1 / (market.Spot * slice.VolatilityTimesSquareRootOfYears);
        var vega = slice.DiscountedSpot * densityAtD1 * slice.SquareRootOfYears;
        var timeDecayFromVolatility = -slice.DiscountedSpot * densityAtD1 * market.Volatility / (2.0 * slice.SquareRootOfYears);

        if (right == OptionRight.Call)
        {
            var probabilityD1 = StandardNormalDistribution.CumulativeProbability(d1);
            var probabilityD2 = StandardNormalDistribution.CumulativeProbability(d2);
            return new OptionValuation(
                TheoreticalValue: (slice.DiscountedSpot * probabilityD1) - (discountedStrike * probabilityD2),
                Delta: slice.DividendDiscountFactor * probabilityD1,
                Gamma: gamma,
                Vega: vega,
                Theta: timeDecayFromVolatility - (market.RiskFreeRate * discountedStrike * probabilityD2) + (market.DividendYield * slice.DiscountedSpot * probabilityD1),
                Rho: discountedStrike * slice.YearsToExpiry * probabilityD2);
        }

        var probabilityMinusD1 = StandardNormalDistribution.CumulativeProbability(-d1);
        var probabilityMinusD2 = StandardNormalDistribution.CumulativeProbability(-d2);
        return new OptionValuation(
            TheoreticalValue: (discountedStrike * probabilityMinusD2) - (slice.DiscountedSpot * probabilityMinusD1),
            Delta: -slice.DividendDiscountFactor * probabilityMinusD1,
            Gamma: gamma,
            Vega: vega,
            Theta: timeDecayFromVolatility + (market.RiskFreeRate * discountedStrike * probabilityMinusD2) - (market.DividendYield * slice.DiscountedSpot * probabilityMinusD1),
            Rho: -discountedStrike * slice.YearsToExpiry * probabilityMinusD2);
    }

    private static OptionValuation ValueAtExpiry(double spot, OptionRight right, double strike)
    {
        var isInTheMoney = right == OptionRight.Call ? spot > strike : spot < strike;
        var intrinsicValue = right == OptionRight.Call ? Math.Max(spot - strike, 0) : Math.Max(strike - spot, 0);
        var deltaInTheMoney = right == OptionRight.Call ? 1.0 : -1.0;
        var delta = isInTheMoney ? deltaInTheMoney : 0.0;
        return new OptionValuation(intrinsicValue, delta, 0, 0, 0, 0);
    }
}
