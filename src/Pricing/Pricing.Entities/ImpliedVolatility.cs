namespace Pricing.Entities;

public static class ImpliedVolatility
{
    public const double LowestVolatility = 0.0001;
    public const double HighestVolatility = 10.0;
    private const double PriceTolerance = 1e-9;
    private const int MaximumIterations = 100;

    public static double Solve(UnderlyingMarket market, OptionRight right, double strike, double yearsToExpiry, double premium, double startingVolatility = double.NaN)
    {
        if (!(premium > 0) || !(yearsToExpiry > 0) || !(strike > 0) || !(market.Spot > 0))
        {
            return double.NaN;
        }

        var discountedSpot = market.Spot * Math.Exp(-market.DividendYield * yearsToExpiry);
        var discountedStrike = strike * Math.Exp(-market.RiskFreeRate * yearsToExpiry);
        var lowestPremium = right == OptionRight.Call ? Math.Max(discountedSpot - discountedStrike, 0) : Math.Max(discountedStrike - discountedSpot, 0);
        var highestPremium = right == OptionRight.Call ? discountedSpot : discountedStrike;
        if (premium <= lowestPremium || premium >= highestPremium)
        {
            return double.NaN;
        }

        var lower = LowestVolatility;
        var upper = HighestVolatility;
        var volatility = startingVolatility is > LowestVolatility and < HighestVolatility
            ? startingVolatility
            : Math.Clamp(Math.Sqrt(2 * Math.PI / yearsToExpiry) * premium / market.Spot, LowestVolatility, HighestVolatility);
        var tolerance = PriceTolerance * Math.Max(1, premium);
        for (var iteration = 0; iteration < MaximumIterations; iteration++)
        {
            var valuation = PremiumAt(market, right, strike, yearsToExpiry, volatility);
            var mispricing = valuation.TheoreticalValue - premium;
            if (Math.Abs(mispricing) <= tolerance)
            {
                return volatility;
            }

            if (mispricing > 0)
            {
                upper = volatility;
            }
            else
            {
                lower = volatility;
            }

            var newtonStep = volatility - (mispricing / valuation.Vega);
            volatility = valuation.Vega > 1e-12 && newtonStep > lower && newtonStep < upper ? newtonStep : (lower + upper) / 2;
            if (upper - lower < 1e-12)
            {
                return volatility;
            }
        }

        return volatility;
    }

    private static OptionValuation PremiumAt(UnderlyingMarket market, OptionRight right, double strike, double yearsToExpiry, double volatility) =>
        BlackScholesModel.Value(ExpirySlice.ForTimeToExpiry(market with { Volatility = volatility }, yearsToExpiry), right, strike);
}
