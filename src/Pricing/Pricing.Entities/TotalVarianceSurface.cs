namespace Pricing.Entities;

public interface ITotalVarianceSurface
{
    double TotalVarianceAt(double logMoneyness, double yearsToExpiry);
}

public static class StaticArbitrageCheck
{
    public const string CalendarArbitrage = "calendar";
    public const string ButterflyArbitrage = "butterfly";
    private const double DerivativeStep = 1e-4;
    private const double Tolerance = 1e-10;

    public static IReadOnlyList<StaticArbitrage> Of(ITotalVarianceSurface surface, IReadOnlyList<double> logMoneyness, IReadOnlyList<double> yearsToExpiry)
    {
        var breaches = new List<StaticArbitrage>();
        foreach (var years in yearsToExpiry)
        {
            foreach (var moneyness in logMoneyness)
            {
                var density = DurrlemanDensity(variance => surface.TotalVarianceAt(variance, years), moneyness);
                if (density < -Tolerance)
                {
                    breaches.Add(new StaticArbitrage(ButterflyArbitrage, years, moneyness, -density));
                }
            }
        }

        var ordered = yearsToExpiry.Order().ToArray();
        for (var index = 1; index < ordered.Length; index++)
        {
            foreach (var moneyness in logMoneyness)
            {
                var decrease = surface.TotalVarianceAt(moneyness, ordered[index - 1]) - surface.TotalVarianceAt(moneyness, ordered[index]);
                if (decrease > Tolerance)
                {
                    breaches.Add(new StaticArbitrage(CalendarArbitrage, ordered[index], moneyness, decrease));
                }
            }
        }

        return breaches;
    }

    public static IReadOnlyList<double> StandardDeviations { get; } = [.. Enumerable.Range(-24, 49).Select(step => step / 4.0)];

    public static IReadOnlyList<StaticArbitrage> WhereQuoted(ITotalVarianceSurface surface, IReadOnlyList<(double YearsToExpiry, double MarketAtTheMoneyVariance)> expiries)
    {
        var breaches = new List<StaticArbitrage>();
        var ordered = expiries.OrderBy(expiry => expiry.YearsToExpiry).ToArray();
        for (var index = 0; index < ordered.Length; index++)
        {
            var years = ordered[index].YearsToExpiry;
            var spread = Math.Sqrt(Math.Max(ordered[index].MarketAtTheMoneyVariance, 1e-10));
            foreach (var moneyness in StandardDeviations.Select(deviations => deviations * spread))
            {
                var density = DurrlemanDensity(variance => surface.TotalVarianceAt(variance, years), moneyness);
                if (density < -Tolerance)
                {
                    breaches.Add(new StaticArbitrage(ButterflyArbitrage, years, moneyness, -density));
                }

                if (index == 0)
                {
                    continue;
                }

                var decrease = surface.TotalVarianceAt(moneyness, ordered[index - 1].YearsToExpiry) - surface.TotalVarianceAt(moneyness, years);
                if (decrease > Tolerance)
                {
                    breaches.Add(new StaticArbitrage(CalendarArbitrage, years, moneyness, decrease));
                }
            }
        }

        return breaches;
    }

    public static double DurrlemanDensity(Func<double, double> totalVariance, double logMoneyness)
    {
        var variance = totalVariance(logMoneyness);
        if (!(variance > 0))
        {
            return 0;
        }

        var above = totalVariance(logMoneyness + DerivativeStep);
        var below = totalVariance(logMoneyness - DerivativeStep);
        var slope = (above - below) / (2 * DerivativeStep);
        var convexity = (above - (2 * variance) + below) / (DerivativeStep * DerivativeStep);
        var skewTerm = 1 - (logMoneyness * slope / (2 * variance));
        return (skewTerm * skewTerm) - (slope * slope / 4 * ((1 / variance) + 0.25)) + (convexity / 2);
    }
}

public static class NormalisedBlack
{
    private const double LargestTotalVariance = 16;

    public static double CallPrice(double logMoneyness, double totalVariance)
    {
        if (!(totalVariance > 0))
        {
            return Math.Max(1 - Math.Exp(logMoneyness), 0);
        }

        var deviation = Math.Sqrt(totalVariance);
        var above = (-logMoneyness / deviation) + (deviation / 2);
        return StandardNormalDistribution.CumulativeProbability(above) - (Math.Exp(logMoneyness) * StandardNormalDistribution.CumulativeProbability(above - deviation));
    }

    public static double PutPrice(double logMoneyness, double totalVariance)
    {
        if (!(totalVariance > 0))
        {
            return Math.Max(Math.Exp(logMoneyness) - 1, 0);
        }

        var deviation = Math.Sqrt(totalVariance);
        var above = (-logMoneyness / deviation) + (deviation / 2);
        return (Math.Exp(logMoneyness) * StandardNormalDistribution.CumulativeProbability(deviation - above)) - StandardNormalDistribution.CumulativeProbability(-above);
    }

    public static double OutOfTheMoneyPrice(double logMoneyness, double totalVariance) =>
        logMoneyness < 0 ? PutPrice(logMoneyness, totalVariance) : CallPrice(logMoneyness, totalVariance);

    public static double TotalVarianceOf(double logMoneyness, double outOfTheMoneyPrice)
    {
        var ceiling = logMoneyness < 0 ? Math.Exp(logMoneyness) : 1;
        if (!(outOfTheMoneyPrice > 0) || !(outOfTheMoneyPrice < ceiling))
        {
            return outOfTheMoneyPrice <= 0 ? 0 : LargestTotalVariance;
        }

        var (low, high) = (0.0, LargestTotalVariance);
        for (var iteration = 0; iteration < 80; iteration++)
        {
            var middle = (low + high) / 2;
            (low, high) = OutOfTheMoneyPrice(logMoneyness, middle) < outOfTheMoneyPrice ? (middle, high) : (low, middle);
        }

        return (low + high) / 2;
    }
}
