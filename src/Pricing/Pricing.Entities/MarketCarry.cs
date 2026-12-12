namespace Pricing.Entities;

public readonly record struct MarketCarry(double Forward, double DiscountFactor, int PairedStrikes)
{
    public const int MinimumPairedStrikes = 3;
    public const double NearTheMoneyWindow = 0.25;
    public const double MaximumRateGapToTheCalibratedRate = 0.25;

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
        double spot,
        double yearsToExpiry,
        double calibratedRiskFreeRate)
    {
        if (!(spot > 0) || !(yearsToExpiry > 0))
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

            var midAndSpread = (quote.MidPrice, quote.AskPrice - quote.BidPrice);
            if (rights[index] == OptionRight.Call)
            {
                callMidByStrike[strikes[index]] = midAndSpread;
            }
            else
            {
                putMidByStrike[strikes[index]] = midAndSpread;
            }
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

        var strikeVariance = (weights * sumStrikeSquared) - (sumStrike * sumStrike);
        if (paired < MinimumPairedStrikes || !(strikeVariance > 0))
        {
            return null;
        }

        var regressed = -((weights * sumStrikeDifference) - (sumStrike * sumDifference)) / strikeVariance;
        if (!(regressed > 0))
        {
            return null;
        }

        var discountFactor = ImpliesAPlausibleRate(regressed, yearsToExpiry, calibratedRiskFreeRate)
            ? regressed
            : Math.Exp(-calibratedRiskFreeRate * yearsToExpiry);
        var forward = (sumStrike + (sumDifference / discountFactor)) / weights;
        return Math.Abs(Math.Log(forward / spot)) <= NearTheMoneyWindow ? new MarketCarry(forward, discountFactor, paired) : null;
    }

    private static bool ImpliesAPlausibleRate(double discountFactor, double yearsToExpiry, double calibratedRiskFreeRate) =>
        Math.Abs((-Math.Log(discountFactor) / yearsToExpiry) - calibratedRiskFreeRate) <= MaximumRateGapToTheCalibratedRate;
}
