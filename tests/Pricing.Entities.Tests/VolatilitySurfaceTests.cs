using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;

namespace Pricing.Entities.Tests;

public sealed record SurfaceCase(double[] VarianceIncrements, double[] Correlations, double[] CurvatureShares);

public static class SurfaceArbitrary
{
    public static Arbitrary<SurfaceCase> Cases() =>
        (from count in Gen.Choose(2, 10)
         from increments in Gen.Choose(1, 400).ArrayOf(count)
         from correlations in Gen.Choose(-95, 95).ArrayOf(count)
         from shares in Gen.Choose(0, 100).ArrayOf(count)
         select new SurfaceCase(
             [.. increments.Select(increment => increment / 10_000.0)],
             [.. correlations.Select(correlation => correlation / 100.0)],
             [.. shares.Select(share => share / 100.0)]))
        .ToArbitrary();
}

public sealed class VolatilitySurfaceTests
{
    private static readonly double[] ExpiryYears = [0.003, 0.01, 0.02, 0.05, 0.08, 0.15, 0.25, 0.5, 1.0, 2.0];
    private static readonly double[] MoneynessGrid = [.. Enumerable.Range(-60, 121).Select(step => step / 40.0)];
    private static readonly double[] YearsGrid = [0.001, 0.003, 0.006, 0.01, 0.015, 0.02, 0.035, 0.05, 0.08, 0.1, 0.15, 0.2, 0.25, 0.4, 0.5, 0.75, 1.0, 1.5, 2.0, 3.0];

    private static VolatilitySurface Admissible(SurfaceCase surfaceCase)
    {
        var slices = new List<SurfaceSlice>();
        SurfaceSlice? previous = null;
        var variance = 0.0;
        for (var index = 0; index < surfaceCase.VarianceIncrements.Length; index++)
        {
            variance += surfaceCase.VarianceIncrements[index];
            var correlation = surfaceCase.Correlations[index];
            var (lowest, highest) = VolatilitySurface.CurvatureBounds(variance, correlation, previous);
            if (!(highest > lowest))
            {
                break;
            }

            var slice = new SurfaceSlice(ExpiryYears[index], variance, correlation, lowest + ((highest - lowest) * surfaceCase.CurvatureShares[index]));
            slices.Add(slice);
            previous = slice;
        }

        return new VolatilitySurface(slices, 0);
    }

    private static VolatilitySurface Known() =>
        new(
        [
            new SurfaceSlice(0.02, 0.6 * 0.6 * 0.02, -0.2, 0.05),
            new SurfaceSlice(0.08, 0.55 * 0.55 * 0.08, -0.25, 0.12),
            new SurfaceSlice(0.25, 0.5 * 0.5 * 0.25, -0.3, 0.22),
            new SurfaceSlice(0.5, 0.5 * 0.5 * 0.5, -0.35, 0.32),
            new SurfaceSlice(1.0, 0.48 * 0.48 * 1.0, -0.4, 0.45),
        ],
        0);

    private static CalibratedExpiry MarketOf(VolatilitySurface surface, double years, double forward)
    {
        SmileObservation[] observations =
        [
            .. Enumerable.Range(-12, 25)
                .Select(step => forward * Math.Exp(step * 0.06 * Math.Sqrt(Math.Max(years, 0.05))))
                .Select(strike => new SmileObservation(strike, surface.VolatilityAt(strike, forward, years), 1.0)),
        ];
        return new CalibratedExpiry(years, forward, surface.AtTheMoneyTotalVarianceAt(years), observations);
    }

    [Property(Arbitrary = [typeof(SurfaceArbitrary)], MaxTest = 500)]
    public void Every_surface_within_the_calibrated_bounds_is_free_of_static_arbitrage_at_listed_and_unlisted_expiries(SurfaceCase surfaceCase)
    {
        var surface = Admissible(surfaceCase);

        surface.StaticArbitrages(MoneynessGrid, YearsGrid).ShouldBeEmpty();
    }

    [Fact]
    public void Calibration_recovers_a_surface_whose_skew_changes_with_maturity_from_the_quotes_it_produced()
    {
        var known = Known();
        CalibratedExpiry[] market = [.. known.Slices.Select(slice => MarketOf(known, slice.YearsToExpiry, 60_000 * Math.Exp(0.03 * slice.YearsToExpiry)))];

        var fitted = SurfaceCalibration.Fit(market).ShouldNotBeNull();

        fitted.RootMeanSquareError.ShouldBeLessThan(0.002);
        fitted.Slices.Select(slice => slice.Correlation).ShouldBe(known.Slices.Select(slice => slice.Correlation), 0.05);
        fitted.StaticArbitrages(MoneynessGrid, YearsGrid).ShouldBeEmpty();
    }

    [Fact]
    public void An_unlisted_expiry_between_two_listed_ones_is_valued_between_them()
    {
        var known = Known();

        var between = known.TotalVarianceAt(0, 0.375);

        between.ShouldBeGreaterThan(known.TotalVarianceAt(0, 0.25));
        between.ShouldBeLessThan(known.TotalVarianceAt(0, 0.5));
        known.SliceAt(0.375).Correlation.ShouldBeInRange(-0.35, -0.3);
    }

    [Fact]
    public void A_curvature_beyond_the_butterfly_bound_is_reported_as_an_arbitrage()
    {
        var tooCurved = new VolatilitySurface([new SurfaceSlice(0.25, 0.04, -0.5, 3.0)], 0);

        tooCurved.StaticArbitrages(MoneynessGrid, [0.25]).ShouldContain(breach => breach.Kind == VolatilitySurface.ButterflyArbitrage);
    }

    [Fact]
    public void A_variance_falling_with_maturity_is_reported_as_a_calendar_arbitrage()
    {
        var falling = new VolatilitySurface([new SurfaceSlice(0.25, 0.04, 0, 0.1), new SurfaceSlice(0.5, 0.02, 0, 0.1)], 0);

        falling.StaticArbitrages([0.0], [0.25, 0.5]).ShouldContain(breach => breach.Kind == VolatilitySurface.CalendarArbitrage && breach.YearsToExpiry == 0.5);
    }

    [Fact]
    public void Curvature_bounds_follow_the_butterfly_and_calendar_conditions()
    {
        VolatilitySurface.CurvatureBounds(0.04, -0.5, null).ShouldBe((0, Math.Min(4 / 1.5, Math.Sqrt(4 * 0.04 / 1.5))));
        var previous = new SurfaceSlice(0.25, 0.04, -0.5, 0.2);
        var (lowest, highest) = VolatilitySurface.CurvatureBounds(0.06, 0.2, previous);
        lowest.ShouldBe(Math.Max(0.2, Math.Max(0.2 * 1.5 / 0.8, 0.2 * 0.5 / 1.2)), 1e-12);
        highest.ShouldBe(Math.Min(Math.Min(4 / 1.2, Math.Sqrt(4 * 0.06 / 1.2)), 0.2 * 0.06 / 0.04), 1e-12);
    }

    [Fact]
    public void At_the_money_variances_falling_with_maturity_are_pooled_into_an_increasing_term_structure()
    {
        var expiries = new[] { 0.010, 0.030, 0.020, 0.050 }
            .Select((variance, index) => new CalibratedExpiry(0.1 * (index + 1), 100, variance, []))
            .ToArray();

        var pooled = SurfaceCalibration.IncreasingAtTheMoneyVariances(expiries);

        pooled.Select(expiry => expiry.AtTheMoneyTotalVariance).ShouldBe([0.010, 0.025, 0.025, 0.050], 1e-12);
    }

    [Fact]
    public void The_term_structure_is_exact_at_listed_expiries_linear_between_and_proportional_outside()
    {
        var surface = new VolatilitySurface([new SurfaceSlice(0.25, 0.02, -0.3, 0.1), new SurfaceSlice(0.5, 0.05, -0.3, 0.2)], 0);

        surface.AtTheMoneyTotalVarianceAt(0.25).ShouldBe(0.02, 1e-12);
        surface.AtTheMoneyTotalVarianceAt(0.375).ShouldBe(0.035, 1e-12);
        surface.AtTheMoneyTotalVarianceAt(0.125).ShouldBe(0.01, 1e-12);
        surface.AtTheMoneyTotalVarianceAt(1.0).ShouldBe(0.1, 1e-12);
        surface.SliceAt(0.125).Curvature.ShouldBe(0.05, 1e-12);
        surface.SliceAt(1.0).Curvature.ShouldBe(0.2, 1e-12);
        surface.AtTheMoneyTotalVarianceAt(0).ShouldBe(0);
        double.IsNaN(surface.VolatilityAt(0, 100, 0.25)).ShouldBeTrue();
    }

    [Fact]
    public void Fewer_than_two_usable_expiries_make_no_surface()
    {
        var single = MarketOf(Known(), 0.25, 60_000);

        SurfaceCalibration.Fit([single]).ShouldBeNull();
        SurfaceCalibration.Fit([single, single with { Forward = 0 }]).ShouldBeNull();
    }
}
