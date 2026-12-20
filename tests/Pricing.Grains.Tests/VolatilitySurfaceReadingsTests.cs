using Pricing.Contracts;
using Pricing.Entities;
using Pricing.UseCases;

namespace Pricing.Grains.Tests;

public sealed class VolatilitySurfaceReadingsTests
{
    private static readonly VolatilitySurface Surface = new([new SurfaceSlice(0.25, 0.5 * 0.5 * 0.25, -0.3, 0.2), new SurfaceSlice(0.5, 0.48 * 0.48 * 0.5, -0.35, 0.3)], 0.004);

    [Fact]
    public void A_reading_carries_each_model_and_each_slice_with_its_at_the_money_volatility()
    {
        var comparison = new SurfaceAgainstSmiles(2, 0.004, 0.002, 5, 0, Surface)
        {
            Candidates = [new CandidateSurface("eSSVI", 0.004, 0, TimeSpan.FromMilliseconds(1), [0.003, 0.005]) { OutsideTheSpread = 0.02, ShareWithinTheSpread = 0.19 }],
            ExecutableCalendarArbitrages = 1,
        };

        var reading = VolatilitySurfaceReadings.Of(DateTimeOffset.UnixEpoch, comparison);

        (reading.ComparedAt, reading.Expiries, reading.CalendarArbitragesBetweenSmiles, reading.ExecutableCalendarArbitrages).ShouldBe((DateTimeOffset.UnixEpoch, 2, 5, 1));
        reading.Models.ShouldHaveSingleItem().ShouldBe(new VolatilityModelReading("eSSVI", 0.004, 0.02, 0.19, 0));
        reading.Slices.Select(slice => slice.AtTheMoneyVolatility).ShouldBe([0.5, 0.48], 1e-12);
        var expected = DeltaQuotedVolatilities.Of(Surface, 0.5).ShouldNotBeNull();
        reading.Slices[1].ShouldBe(new SurfaceSliceReading(0.5, reading.Slices[1].AtTheMoneyVolatility, -0.35, 0.3, expected.RiskReversal, expected.Butterfly));
        reading.Slices[0].RiskReversal25Delta.ShouldNotBeNull().ShouldBeLessThan(0);
        reading.Slices[0].Butterfly25Delta.ShouldNotBeNull().ShouldBeGreaterThan(0);
    }

    [Fact]
    public void Points_are_read_on_the_surface_at_the_forward_ratio_for_an_unlisted_expiry_and_never_beyond_the_limit()
    {
        var points = VolatilitySurfaceReadings.PointsOf(Surface, 0.375, [0.9, 1, -1, 0]);

        points.Select(point => point.StrikeOverForward).ShouldBe([0.9, 1]);
        points[1].Volatility.ShouldBe(Surface.VolatilityAt(1, 1, 0.375), 1e-15);
        points[0].Volatility.ShouldBeGreaterThan(points[1].Volatility);
        VolatilitySurfaceReadings.PointsOf(Surface, 0.375, [.. Enumerable.Range(1, 500).Select(step => step / 250.0)]).Length.ShouldBe(VolatilitySurfaceReadings.MostPointsPerReading);
        VolatilitySurfaceReadings.PointsOf(Surface, 0, [1.0]).ShouldBeEmpty();
    }
}
