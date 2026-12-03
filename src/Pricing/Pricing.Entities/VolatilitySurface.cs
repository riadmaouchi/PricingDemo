namespace Pricing.Entities;

public readonly record struct SurfaceSlice(double YearsToExpiry, double AtTheMoneyTotalVariance, double Correlation, double Curvature);

public readonly record struct StaticArbitrage(string Kind, double YearsToExpiry, double LogMoneyness, double Breach);

public sealed record VolatilitySurface(IReadOnlyList<SurfaceSlice> Slices, double RootMeanSquareError) : ITotalVarianceSurface
{
    public const string CalendarArbitrage = StaticArbitrageCheck.CalendarArbitrage;
    public const string ButterflyArbitrage = StaticArbitrageCheck.ButterflyArbitrage;

    public static (double Lowest, double Highest) CurvatureBounds(double atTheMoneyTotalVariance, double correlation, SurfaceSlice? previous)
    {
        var highest = Math.Min(4 / (1 + Math.Abs(correlation)), Math.Sqrt(4 * atTheMoneyTotalVariance / (1 + Math.Abs(correlation))));
        if (previous is not { } before)
        {
            return (0, highest);
        }

        var lowest = Math.Max(
            before.Curvature,
            Math.Max(before.Curvature * (1 - before.Correlation) / (1 - correlation), before.Curvature * (1 + before.Correlation) / (1 + correlation)));
        return (lowest, Math.Min(highest, before.Curvature * atTheMoneyTotalVariance / before.AtTheMoneyTotalVariance));
    }

    public SurfaceSlice SliceAt(double yearsToExpiry)
    {
        if (Slices.Count == 0 || !(yearsToExpiry > 0))
        {
            return default;
        }

        var first = Slices[0];
        if (yearsToExpiry <= first.YearsToExpiry)
        {
            var share = yearsToExpiry / first.YearsToExpiry;
            return first with { YearsToExpiry = yearsToExpiry, AtTheMoneyTotalVariance = first.AtTheMoneyTotalVariance * share, Curvature = first.Curvature * share };
        }

        for (var index = 1; index < Slices.Count; index++)
        {
            var later = Slices[index];
            if (yearsToExpiry <= later.YearsToExpiry)
            {
                var earlier = Slices[index - 1];
                var share = (yearsToExpiry - earlier.YearsToExpiry) / (later.YearsToExpiry - earlier.YearsToExpiry);
                var curvature = Between(earlier.Curvature, later.Curvature, share);
                var skew = Between(earlier.Correlation * earlier.Curvature, later.Correlation * later.Curvature, share);
                return new SurfaceSlice(
                    yearsToExpiry,
                    Between(earlier.AtTheMoneyTotalVariance, later.AtTheMoneyTotalVariance, share),
                    curvature > 0 ? skew / curvature : 0,
                    curvature);
            }
        }

        var last = Slices[^1];
        return last with { YearsToExpiry = yearsToExpiry, AtTheMoneyTotalVariance = last.AtTheMoneyTotalVariance * yearsToExpiry / last.YearsToExpiry };
    }

    public double AtTheMoneyTotalVarianceAt(double yearsToExpiry) => SliceAt(yearsToExpiry).AtTheMoneyTotalVariance;

    public double TotalVarianceAt(double logMoneyness, double yearsToExpiry) => TotalVariance(logMoneyness, SliceAt(yearsToExpiry));

    public double VolatilityAt(double strike, double forward, double yearsToExpiry)
    {
        if (!(strike > 0) || !(forward > 0) || !(yearsToExpiry > 0))
        {
            return double.NaN;
        }

        return Math.Sqrt(Math.Max(TotalVarianceAt(Math.Log(strike / forward), yearsToExpiry), 0) / yearsToExpiry);
    }

    public IReadOnlyList<StaticArbitrage> StaticArbitrages(IReadOnlyList<double> logMoneyness, IReadOnlyList<double> yearsToExpiry) =>
        StaticArbitrageCheck.Of(this, logMoneyness, yearsToExpiry);

    public static double TotalVariance(double logMoneyness, SurfaceSlice slice)
    {
        if (!(slice.AtTheMoneyTotalVariance > 0))
        {
            return 0;
        }

        var scaled = slice.Curvature / slice.AtTheMoneyTotalVariance * logMoneyness;
        var correlation = slice.Correlation;
        return slice.AtTheMoneyTotalVariance / 2
            * (1 + (correlation * scaled) + Math.Sqrt(((scaled + correlation) * (scaled + correlation)) + 1 - (correlation * correlation)));
    }

    private static double Between(double from, double to, double share) => from + (share * (to - from));
}
