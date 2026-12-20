using Pricing.Contracts;
using Pricing.Entities;
using Pricing.UseCases;

namespace Pricing.Grains;

public static class VolatilitySurfaceReadings
{
    public const int MostPointsPerReading = 200;

    public static VolatilitySurfaceReading Of(DateTimeOffset comparedAt, SurfaceAgainstSmiles comparison) =>
        new(
            comparedAt,
            comparison.Expiries,
            comparison.CalendarArbitragesBetweenSmiles,
            comparison.ExecutableCalendarArbitrages,
            [.. comparison.Candidates.Select(candidate => new VolatilityModelReading(candidate.Model, candidate.VolatilityError, candidate.OutsideTheSpread, candidate.ShareWithinTheSpread, candidate.StaticArbitrages))],
            [.. comparison.Surface.Slices.Select(slice => SliceOf(comparison.Surface, slice))]);

    private static SurfaceSliceReading SliceOf(VolatilitySurface surface, SurfaceSlice slice)
    {
        var quoted = DeltaQuotedVolatilities.Of(surface, slice.YearsToExpiry);
        return new SurfaceSliceReading(
            slice.YearsToExpiry,
            Math.Sqrt(slice.AtTheMoneyTotalVariance / slice.YearsToExpiry),
            slice.Correlation,
            slice.Curvature,
            quoted is { RiskReversal: var riskReversal } && double.IsFinite(riskReversal) ? riskReversal : null,
            quoted is { Butterfly: var butterfly } && double.IsFinite(butterfly) ? butterfly : null);
    }

    public static SurfaceVolatilityPoint[] PointsOf(VolatilitySurface surface, double yearsToExpiry, IReadOnlyList<double> strikesOverForward)
    {
        if (!(yearsToExpiry > 0))
        {
            return [];
        }

        return
        [
            .. strikesOverForward
                .Take(MostPointsPerReading)
                .Where(strikeOverForward => strikeOverForward > 0)
                .Select(strikeOverForward => new SurfaceVolatilityPoint(strikeOverForward, surface.VolatilityAt(strikeOverForward, 1, yearsToExpiry))),
        ];
    }
}
