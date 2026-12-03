namespace Pricing.Entities;

public readonly record struct MarketCarry(double Forward, double DiscountFactor, int PairedStrikes)
{
    public const int MinimumPairedStrikes = 3;
    public const double NearTheMoneyWindow = 0.25;

    public UnderlyingMarket Apply(UnderlyingMarket market, double yearsToExpiry)
    {
        if (!(yearsToExpiry > 0))
        {
            return market;
        }

        var riskFreeRate = -Math.Log(DiscountFactor) / yearsToExpiry;
        var carry = Math.Log(Forward / market.Spot) / yearsToExpiry;
        return market with { RiskFreeRate = riskFreeRate, DividendYield = riskFreeRate - carry };
    }

    public static MarketCarry? ImpliedByPutCallParity(
        ReadOnlySpan<double> strikes,
        ReadOnlySpan<OptionRight> rights,
        ReadOnlySpan<OptionMarketQuote> quotes,
        double spot)
    {
        if (!(spot > 0))
        {
            return null;
        }

        var callMidByStrike = new Dictionary<double, (double Mid, double Spread)>();
        var putMidByStrike = new Dictionary<double, (double Mid, double Spread)>();
        for (var index = 0; index < strikes.Length; index++)
        {
            var quote = quotes[index];
            var isNearTheMoney = Math.Abs(Math.Log(strikes[index] / spot)) <= NearTheMoneyWindow;
            if (!isNearTheMoney || !(quote.MidPrice > 0) || !(quote.AskPrice > quote.BidPrice))
            {
                continue;
            }

            var sideByStrike = rights[index] == OptionRight.Call ? callMidByStrike : putMidByStrike;
            sideByStrike[strikes[index]] = (quote.MidPrice, quote.AskPrice - quote.BidPrice);
        }

        double weights = 0, sumStrike = 0, sumDifference = 0, sumStrikeSquared = 0, sumStrikeDifference = 0;
        var paired = 0;
        foreach (var (strike, call) in callMidByStrike)
        {
            if (!putMidByStrike.TryGetValue(strike, out var put))
            {
                continue;
            }

            var weight = 1 / (call.Spread + put.Spread);
            var difference = call.Mid - put.Mid;
            weights += weight;
            sumStrike += weight * strike;
            sumDifference += weight * difference;
            sumStrikeSquared += weight * strike * strike;
            sumStrikeDifference += weight * strike * difference;
            paired++;
        }

        if (paired < MinimumPairedStrikes)
        {
            return null;
        }

        var strikeVariance = (weights * sumStrikeSquared) - (sumStrike * sumStrike);
        if (!(strikeVariance > 0))
        {
            return null;
        }

        var slope = ((weights * sumStrikeDifference) - (sumStrike * sumDifference)) / strikeVariance;
        var intercept = (sumDifference - (slope * sumStrike)) / weights;
        var discountFactor = -slope;
        var forward = intercept / discountFactor;
        var isPlausible = discountFactor is > 0.5 and <= 1.05 && Math.Abs(Math.Log(forward / spot)) <= NearTheMoneyWindow;
        return isPlausible ? new MarketCarry(forward, discountFactor, paired) : null;
    }
}
