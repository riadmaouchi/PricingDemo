namespace Pricing.Entities;

public sealed record CalibratedExpiry(double YearsToExpiry, double Forward, double AtTheMoneyTotalVariance, IReadOnlyList<SmileObservation> Observations, IReadOnlyList<OptionImpliedVolatilities>? Spreads = null);

public readonly record struct SurfaceExpiry(double YearsToExpiry, double AtTheMoneyTotalVariance);

public static class SurfaceCalibration
{
    public const int MinimumExpiries = 2;

    public static VolatilitySurface? Fit(IReadOnlyList<CalibratedExpiry> expiries)
    {
        var usable = expiries
            .Where(expiry => expiry.YearsToExpiry > 0 && expiry.Forward > 0 && expiry.AtTheMoneyTotalVariance > 0)
            .OrderBy(expiry => expiry.YearsToExpiry)
            .ToArray();
        if (usable.Length < MinimumExpiries)
        {
            return null;
        }

        var atTheMoney = IncreasingAtTheMoneyVariances(usable);
        var slices = new SurfaceSlice[usable.Length];
        SurfaceSlice? previous = null;
        for (var index = 0; index < usable.Length; index++)
        {
            var points = PointsOf(usable[index]);
            var theta = atTheMoney[index].AtTheMoneyTotalVariance;
            var before = previous;
            var years = usable[index].YearsToExpiry;
            var best = new[] { -0.6, -0.2, 0.2 }
                .Select(correlation => NelderMead.Minimise([Math.Atanh(correlation), 0.0], parameters => SliceError(Decoded(parameters, theta, years, before), points)))
                .Select(parameters => Decoded(parameters, theta, years, before))
                .MinBy(slice => SliceError(slice, points));
            if (double.IsNaN(best.Curvature))
            {
                best = before is { } kept
                    ? new SurfaceSlice(usable[index].YearsToExpiry, theta, kept.Correlation, kept.Curvature * theta / kept.AtTheMoneyTotalVariance)
                    : new SurfaceSlice(usable[index].YearsToExpiry, theta, 0, 0);
            }

            slices[index] = best;
            previous = best;
        }

        var surface = new VolatilitySurface(slices, double.NaN);
        return surface with { RootMeanSquareError = VolatilityError(surface, usable) };
    }

    public static IReadOnlyList<SurfaceExpiry> IncreasingAtTheMoneyVariances(IReadOnlyList<CalibratedExpiry> orderedExpiries)
    {
        var blocks = new List<(double Sum, int Count, int First)>();
        for (var index = 0; index < orderedExpiries.Count; index++)
        {
            blocks.Add((orderedExpiries[index].AtTheMoneyTotalVariance, 1, index));
            while (blocks.Count > 1 && blocks[^2].Sum / blocks[^2].Count > blocks[^1].Sum / blocks[^1].Count)
            {
                var merged = (blocks[^2].Sum + blocks[^1].Sum, blocks[^2].Count + blocks[^1].Count, blocks[^2].First);
                blocks.RemoveRange(blocks.Count - 2, 2);
                blocks.Add(merged);
            }
        }

        var variances = new SurfaceExpiry[orderedExpiries.Count];
        foreach (var (sum, count, first) in blocks)
        {
            for (var index = first; index < first + count; index++)
            {
                variances[index] = new SurfaceExpiry(orderedExpiries[index].YearsToExpiry, sum / count);
            }
        }

        return variances;
    }

    private static QuotedTotalVariance[] PointsOf(CalibratedExpiry expiry) =>
        QuotedTotalVariance.Of(expiry.Observations, expiry.Spreads, expiry.Forward, expiry.YearsToExpiry);

    private static SurfaceSlice Decoded(double[] parameters, double theta, double yearsToExpiry, SurfaceSlice? previous)
    {
        var correlation = Math.Tanh(parameters[0]) * 0.999;
        var (lowest, highest) = VolatilitySurface.CurvatureBounds(theta, correlation, previous);
        var curvature = highest > lowest ? lowest + ((highest - lowest) * Logistic(parameters[1])) : double.NaN;
        return new SurfaceSlice(yearsToExpiry, theta, correlation, curvature);
    }

    private static double Logistic(double value) => 1 / (1 + Math.Exp(-value));

    private static double SliceError(SurfaceSlice slice, QuotedTotalVariance[] points)
    {
        if (double.IsNaN(slice.Curvature))
        {
            return double.MaxValue;
        }

        var error = 0.0;
        foreach (var point in points)
        {
            error += point.Cost(VolatilitySurface.TotalVariance(point.LogMoneyness, slice));
        }

        return error;
    }

    private static double VolatilityError(VolatilitySurface surface, CalibratedExpiry[] expiries)
    {
        var squared = 0.0;
        var count = 0;
        foreach (var expiry in expiries)
        {
            foreach (var observation in expiry.Observations.Where(observation => observation is { Strike: > 0, Volatility: > 0 }))
            {
                var gap = surface.VolatilityAt(observation.Strike, expiry.Forward, expiry.YearsToExpiry) - observation.Volatility;
                squared += gap * gap;
                count++;
            }
        }

        return count == 0 ? 0 : Math.Sqrt(squared / count);
    }
}
