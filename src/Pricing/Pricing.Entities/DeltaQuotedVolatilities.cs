namespace Pricing.Entities;

public readonly record struct DeltaQuotedVolatilities(double AtTheMoney, double Call25Delta, double Put25Delta)
{
    public const double QuotedDelta = 0.25;
    private const int Bisections = 80;

    public double RiskReversal => Call25Delta - Put25Delta;

    public double Butterfly => (Call25Delta + Put25Delta) / 2 - AtTheMoney;

    public static DeltaQuotedVolatilities? Of(ITotalVarianceSurface surface, double yearsToExpiry)
    {
        if (!(yearsToExpiry > 0))
        {
            return null;
        }

        var atTheMoneyVariance = surface.TotalVarianceAt(0, yearsToExpiry);
        if (!(atTheMoneyVariance > 0))
        {
            return null;
        }

        var width = 10 * Math.Sqrt(atTheMoneyVariance);
        var call = LogMoneynessWithCallDelta(surface, yearsToExpiry, QuotedDelta, width);
        var put = LogMoneynessWithCallDelta(surface, yearsToExpiry, 1 - QuotedDelta, width);
        return call is { } callMoneyness && put is { } putMoneyness
            ? new DeltaQuotedVolatilities(
                VolatilityAt(surface, 0, yearsToExpiry),
                VolatilityAt(surface, callMoneyness, yearsToExpiry),
                VolatilityAt(surface, putMoneyness, yearsToExpiry))
            : null;
    }

    private static double VolatilityAt(ITotalVarianceSurface surface, double logMoneyness, double yearsToExpiry) =>
        Math.Sqrt(Math.Max(surface.TotalVarianceAt(logMoneyness, yearsToExpiry), 0) / yearsToExpiry);

    private static double CallDeltaAt(ITotalVarianceSurface surface, double logMoneyness, double yearsToExpiry)
    {
        var variance = surface.TotalVarianceAt(logMoneyness, yearsToExpiry);
        return variance > 0
            ? StandardNormalDistribution.CumulativeProbability((-logMoneyness + variance / 2) / Math.Sqrt(variance))
            : logMoneyness < 0 ? 1 : 0;
    }

    private static double? LogMoneynessWithCallDelta(ITotalVarianceSurface surface, double yearsToExpiry, double delta, double width)
    {
        var (low, high) = (-width, width);
        if (!(CallDeltaAt(surface, low, yearsToExpiry) >= delta && CallDeltaAt(surface, high, yearsToExpiry) <= delta))
        {
            return null;
        }

        for (var bisection = 0; bisection < Bisections; bisection++)
        {
            var middle = (low + high) / 2;
            if (CallDeltaAt(surface, middle, yearsToExpiry) > delta)
            {
                low = middle;
            }
            else
            {
                high = middle;
            }
        }

        return (low + high) / 2;
    }
}
