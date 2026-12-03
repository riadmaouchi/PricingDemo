using Pricing.Entities;

namespace Pricing.UseCases;

public sealed record ExpirySmile(DateOnly ExpiryDate, DateTimeOffset ValuedAt, double Forward, VolatilitySmile Smile, IReadOnlyList<SmileObservation> Observations, IReadOnlyList<OptionImpliedVolatilities>? Spreads = null);

public readonly record struct ExpiryError(DateOnly ExpiryDate, double YearsToExpiry, double SurfaceVolatilityError, double SmileVolatilityError);

public sealed record CandidateSurface(string Model, double VolatilityError, int StaticArbitrages, TimeSpan Calibration, IReadOnlyList<double> ErrorByExpiry)
{
    public double OutsideTheSpread { get; init; }

    public double ShareWithinTheSpread { get; init; }
}

public sealed record SurfaceAgainstSmiles(
    int Expiries,
    double SurfaceVolatilityError,
    double SmilesVolatilityError,
    int CalendarArbitragesBetweenSmiles,
    int StaticArbitragesOfTheSurface,
    VolatilitySurface Surface)
{
    public IReadOnlyList<ExpiryError> ByExpiry { get; init; } = [];

    public IReadOnlyList<CandidateSurface> Candidates { get; init; } = [];

    public int ExecutableCalendarArbitrages { get; init; }
}

public sealed class VolatilitySurfaceComparison(TimeSpan smileLifetime, TimeProvider? timeProvider = null)
{
    private readonly TimeProvider clock = timeProvider ?? TimeProvider.System;
    private readonly Dictionary<DateOnly, ExpirySmile> latestSmiles = [];

    public void Record(ExpirySmile smile)
    {
        if (latestSmiles.TryGetValue(smile.ExpiryDate, out var current) && current.ValuedAt >= smile.ValuedAt)
        {
            return;
        }

        latestSmiles[smile.ExpiryDate] = smile;
    }

    public SurfaceAgainstSmiles? Compare(DateTimeOffset now)
    {
        foreach (var expired in latestSmiles.Values.Where(smile => now - smile.ValuedAt > smileLifetime).Select(smile => smile.ExpiryDate).ToArray())
        {
            latestSmiles.Remove(expired);
        }

        var fresh = latestSmiles.Values.OrderBy(smile => smile.Smile.YearsToExpiry).ToArray();
        var surface = SurfaceCalibration.Fit([.. fresh.Select(smile => new CalibratedExpiry(smile.Smile.YearsToExpiry, smile.Forward, smile.Smile.TotalVarianceAt(0), smile.Observations, smile.Spreads))]);
        if (surface is null)
        {
            return null;
        }

        return new SurfaceAgainstSmiles(
            fresh.Length,
            surface.RootMeanSquareError,
            SmilesError(fresh),
            CalendarArbitragesBetween(fresh),
            StaticArbitrageCheck.WhereQuoted(surface, [.. fresh.Select(smile => (smile.Smile.YearsToExpiry, smile.Smile.TotalVarianceAt(0)))]).Count,
            surface)
        {
            ExecutableCalendarArbitrages = ExecutableCalendarArbitragesBetween(fresh),
            Candidates =
            [
                .. new (string Model, Func<ITotalVarianceSurface?> Calibrate)[]
                {
                    ("smiles valuing today", () => new SmilesAsASurface(fresh)),
                    ("eSSVI", () => surface),
                }.Select(candidate => Measure(candidate.Model, candidate.Calibrate, fresh)).OfType<CandidateSurface>(),
            ],
            ByExpiry =
            [
                .. fresh.Select(smile => new ExpiryError(
                    smile.ExpiryDate,
                    smile.Smile.YearsToExpiry,
                    RootMeanSquare(smile.Observations.Select(observation => surface.VolatilityAt(observation.Strike, smile.Forward, smile.Smile.YearsToExpiry) - observation.Volatility)),
                    SmilesError([smile]))),
            ],
        };
    }

    public static int ExecutableCalendarArbitragesBetween(IReadOnlyList<ExpirySmile> orderedSmiles)
    {
        var breaches = 0;
        for (var index = 1; index < orderedSmiles.Count; index++)
        {
            var shorter = QuotedByStrike(orderedSmiles[index - 1]);
            var longer = QuotedByStrike(orderedSmiles[index]);
            breaches += longer.Count(quote => shorter.TryGetValue(quote.Key, out var nearer) && quote.Value.AskTotalVariance < nearer.BidTotalVariance);
        }

        return breaches;
    }

    private static Dictionary<double, (double BidTotalVariance, double AskTotalVariance)> QuotedByStrike(ExpirySmile smile)
    {
        var quoted = new Dictionary<double, (double, double)>();
        if (smile.Spreads is not { } spreads)
        {
            return quoted;
        }

        var years = smile.Smile.YearsToExpiry;
        for (var index = 0; index < smile.Observations.Count && index < spreads.Count; index++)
        {
            if (spreads[index] is { Bid: > 0, Ask: > 0 } spread)
            {
                quoted[smile.Observations[index].Strike] = (spread.Bid * spread.Bid * years, spread.Ask * spread.Ask * years);
            }
        }

        return quoted;
    }

    public static int CalendarArbitragesBetween(IReadOnlyList<ExpirySmile> orderedSmiles)
    {
        var breaches = 0;
        for (var index = 1; index < orderedSmiles.Count; index++)
        {
            var later = orderedSmiles[index].Smile;
            var spread = Math.Sqrt(Math.Max(later.TotalVarianceAt(0), 1e-10));
            breaches += StaticArbitrageCheck.StandardDeviations.Count(deviations =>
                orderedSmiles[index - 1].Smile.TotalVarianceAt(deviations * spread) > later.TotalVarianceAt(deviations * spread) + 1e-10);
        }

        return breaches;
    }

    private CandidateSurface? Measure(string model, Func<ITotalVarianceSurface?> calibrate, IReadOnlyList<ExpirySmile> smiles)
    {
        var startedAt = clock.GetTimestamp();
        if (calibrate() is not { } candidate)
        {
            return null;
        }

        var calibration = clock.GetElapsedTime(startedAt);
        var byExpiry = smiles.Select(smile => RootMeanSquare(smile.Observations.Select(observation =>
            Math.Sqrt(Math.Max(candidate.TotalVarianceAt(Math.Log(observation.Strike / smile.Forward), smile.Smile.YearsToExpiry), 0) / smile.Smile.YearsToExpiry) - observation.Volatility))).ToArray();
        var everyGap = smiles.SelectMany(smile => smile.Observations.Select(observation =>
            Math.Sqrt(Math.Max(candidate.TotalVarianceAt(Math.Log(observation.Strike / smile.Forward), smile.Smile.YearsToExpiry), 0) / smile.Smile.YearsToExpiry) - observation.Volatility));
        var (outside, within) = AgainstTheSpread(smiles, candidate.TotalVarianceAt);
        return new CandidateSurface(model, RootMeanSquare(everyGap), StaticArbitrageCheck.WhereQuoted(candidate, [.. smiles.Select(smile => (smile.Smile.YearsToExpiry, smile.Smile.TotalVarianceAt(0)))]).Count, calibration, byExpiry)
        {
            OutsideTheSpread = outside,
            ShareWithinTheSpread = within,
        };
    }

    public static (double OutsideTheSpread, double ShareWithinTheSpread) AgainstTheSpread(IReadOnlyList<ExpirySmile> smiles, Func<double, double, double> totalVarianceAt)
    {
        var gaps = new List<double>();
        foreach (var smile in smiles)
        {
            var years = smile.Smile.YearsToExpiry;
            foreach (var quoted in QuotedTotalVariance.Of(smile.Observations, smile.Spreads, smile.Forward, years))
            {
                var model = Math.Sqrt(Math.Max(totalVarianceAt(quoted.LogMoneyness, years), 0) / years);
                var bid = Math.Sqrt(quoted.Bid / years);
                var ask = Math.Sqrt(quoted.Ask / years);
                gaps.Add(model < bid ? bid - model : model > ask ? model - ask : 0);
            }
        }

        return gaps.Count == 0 ? (0, 1) : (RootMeanSquare(gaps), gaps.Count(gap => gap == 0) / (double)gaps.Count);
    }

    private static double RootMeanSquare(IEnumerable<double> gaps)
    {
        var squares = gaps.Select(gap => gap * gap).ToArray();
        return squares.Length == 0 ? 0 : Math.Sqrt(squares.Average());
    }

    private static double SmilesError(IReadOnlyList<ExpirySmile> smiles)
    {
        var squared = 0.0;
        var count = 0;
        foreach (var smile in smiles)
        {
            foreach (var observation in smile.Observations)
            {
                var gap = Math.Sqrt(Math.Max(smile.Smile.TotalVarianceAt(Math.Log(observation.Strike / smile.Forward)), 0) / smile.Smile.YearsToExpiry) - observation.Volatility;
                squared += gap * gap;
                count++;
            }
        }

        return count == 0 ? 0 : Math.Sqrt(squared / count);
    }
}

public sealed class SmilesAsASurface(IReadOnlyList<ExpirySmile> orderedSmiles) : ITotalVarianceSurface
{
    public double TotalVarianceAt(double logMoneyness, double yearsToExpiry)
    {
        var first = orderedSmiles[0].Smile;
        if (yearsToExpiry <= first.YearsToExpiry)
        {
            return first.TotalVarianceAt(logMoneyness) * yearsToExpiry / first.YearsToExpiry;
        }

        for (var index = 1; index < orderedSmiles.Count; index++)
        {
            var later = orderedSmiles[index].Smile;
            if (yearsToExpiry <= later.YearsToExpiry)
            {
                var earlier = orderedSmiles[index - 1].Smile;
                var share = (yearsToExpiry - earlier.YearsToExpiry) / (later.YearsToExpiry - earlier.YearsToExpiry);
                return earlier.TotalVarianceAt(logMoneyness) + (share * (later.TotalVarianceAt(logMoneyness) - earlier.TotalVarianceAt(logMoneyness)));
            }
        }

        var last = orderedSmiles[^1].Smile;
        return last.TotalVarianceAt(logMoneyness) * yearsToExpiry / last.YearsToExpiry;
    }
}
