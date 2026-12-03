namespace Pricing.Entities.Tests;

public sealed class VolatilitySmileTests
{
    private const double Forward = 60_000;
    private const double YearsToExpiry = 0.25;
    private static readonly VolatilitySmile Svi = new(0.04, 0.2, -0.3, 0.05, 0.1, Forward, YearsToExpiry, 0);

    [Fact]
    public void Total_variance_follows_the_raw_svi_formula()
    {
        var distance = 0.2 - 0.05;
        var expected = 0.04 + (0.2 * ((-0.3 * distance) + Math.Sqrt((distance * distance) + 0.01)));

        Svi.TotalVarianceAt(0.2).ShouldBe(expected, 1e-15);
    }

    [Fact]
    public void Volatility_is_the_square_root_of_the_total_variance_per_year()
    {
        var strike = Forward * Math.Exp(0.2);

        Svi.VolatilityAt(strike).ShouldBe(Math.Sqrt(Svi.TotalVarianceAt(0.2) / YearsToExpiry), 1e-12);
        Svi.AtTheMoneyVolatility.ShouldBe(Math.Sqrt(Svi.TotalVarianceAt(0) / YearsToExpiry), 1e-12);
    }

    [Theory]
    [InlineData(0.0, 0.25)]
    [InlineData(-1.0, 0.25)]
    [InlineData(60_000.0, 0.0)]
    public void Has_no_volatility_without_a_strike_or_time(double strike, double years) =>
        double.IsNaN((Svi with { YearsToExpiry = years }).VolatilityAt(strike)).ShouldBeTrue();

    [Fact]
    public void Has_no_volatility_where_the_total_variance_is_not_positive() =>
        double.IsNaN((Svi with { Level = -1 }).VolatilityAt(Forward)).ShouldBeTrue();

    [Fact]
    public void Has_no_volatility_when_the_correction_takes_it_below_zero()
    {
        var corrected = Svi with { Residuals = [new SmileResidual(0, -5, 1)] };

        double.IsNaN(corrected.VolatilityAt(Forward)).ShouldBeTrue();
    }

    [Fact]
    public void The_correction_is_the_kernel_weighted_residual_shrunk_towards_the_svi_curve()
    {
        var corrected = Svi with { Residuals = [new SmileResidual(0.1, 0.02, 3)], ResidualShrinkage = 1 };
        var oneBandwidthAway = 0.1 + VolatilitySmile.ResidualBandwidth;
        var kernel = 3 * Math.Exp(-0.5);

        corrected.ResidualCorrectionAt(0.1).ShouldBe(0.02 * 3 / 4, 1e-15);
        corrected.ResidualCorrectionAt(oneBandwidthAway).ShouldBe(0.02 * kernel / (kernel + 1), 1e-15);
        corrected.VolatilityAt(Forward * Math.Exp(0.1)).ShouldBe(Math.Sqrt(Svi.TotalVarianceAt(0.1) / YearsToExpiry) + 0.015, 1e-12);
    }

    [Fact]
    public void Two_residuals_blend_by_their_kernel_weights()
    {
        var corrected = Svi with { Residuals = [new SmileResidual(-0.02, 0.01, 1), new SmileResidual(0.02, -0.01, 1)] };

        corrected.ResidualCorrectionAt(0).ShouldBe(0, 1e-15);
        corrected.ResidualCorrectionAt(-0.02).ShouldBeGreaterThan(0);
        corrected.ResidualCorrectionAt(0.02).ShouldBeLessThan(0);
    }

    [Fact]
    public void Residuals_beyond_four_bandwidths_are_ignored_on_both_sides()
    {
        var reach = 4 * VolatilitySmile.ResidualBandwidth;
        var corrected = Svi with
        {
            Residuals = [new SmileResidual(-reach - 0.01, 1, 1), new SmileResidual(0, 0.02, 1), new SmileResidual(reach + 0.01, 1, 1)],
        };

        corrected.ResidualCorrectionAt(0).ShouldBe(0.02, 1e-15);
        corrected.ResidualCorrectionAt(reach + 0.02).ShouldBe(1, 1e-12);
    }

    [Fact]
    public void Without_residuals_and_without_shrinkage_there_is_no_correction() =>
        Svi.ResidualCorrectionAt(0).ShouldBe(0);

    [Fact]
    public void The_correction_grid_interpolates_the_kernel_between_its_points()
    {
        var corrected = (Svi with
        {
            Residuals = [new SmileResidual(-0.05, 0.01, 2), new SmileResidual(0.05, -0.02, 1)],
            ResidualShrinkage = 0.5,
        }).WithCorrectionGrid(0.01);

        corrected.CorrectionGridStep.ShouldBe(0.01);
        corrected.CorrectionGridStart.ShouldBe(-0.05 - (4 * VolatilitySmile.ResidualBandwidth), 1e-15);
        foreach (var logMoneyness in new[] { -0.1, -0.05, -0.012, 0.0, 0.033, 0.05, 0.11 })
        {
            corrected.InterpolatedCorrectionAt(logMoneyness).ShouldBe(corrected.ResidualCorrectionAt(logMoneyness), 2e-4);
        }

        corrected.CorrectionGrid.Count.ShouldBe((int)Math.Ceiling((0.1 + (8 * VolatilitySmile.ResidualBandwidth)) / 0.01) + 1);
    }

    [Fact]
    public void Outside_the_correction_grid_the_smile_is_the_svi_curve()
    {
        var corrected = (Svi with { Residuals = [new SmileResidual(0, 0.01, 1)] }).WithCorrectionGrid(0.01);
        var reach = 4 * VolatilitySmile.ResidualBandwidth;

        corrected.InterpolatedCorrectionAt(-reach - 0.001).ShouldBe(0);
        corrected.InterpolatedCorrectionAt(reach + 0.001).ShouldBe(0);
        corrected.InterpolatedCorrectionAt(-reach).ShouldBe(0);
        corrected.InterpolatedCorrectionAt(0.0).ShouldBe(0.01, 1e-12);
    }

    [Fact]
    public void A_smile_without_residuals_keeps_no_grid() =>
        Svi.WithCorrectionGrid(0.01).CorrectionGrid.ShouldBeEmpty();

    [Fact]
    public void A_zero_total_variance_has_no_volatility() =>
        double.IsNaN((Svi with { Level = 0, WingSlope = 0 }).VolatilityAt(Forward)).ShouldBeTrue();

    [Fact]
    public void A_correction_cancelling_the_volatility_exactly_leaves_no_volatility()
    {
        var sviVolatility = Math.Sqrt(Svi.TotalVarianceAt(0) / YearsToExpiry);
        var cancelled = Svi with { Residuals = [new SmileResidual(0, -sviVolatility, 1)] };

        double.IsNaN(cancelled.VolatilityAt(Forward)).ShouldBeTrue();
    }

    [Fact]
    public void The_last_point_of_the_correction_grid_is_already_outside_it()
    {
        var corrected = (Svi with { Residuals = [new SmileResidual(0, 0.01, 1)] }).WithCorrectionGrid(0.01);
        var lastPoint = corrected.CorrectionGridStart + ((corrected.CorrectionGrid.Count - 1) * corrected.CorrectionGridStep);

        corrected.InterpolatedCorrectionAt(lastPoint).ShouldBe(0);
    }

    [Fact]
    public void Residuals_exactly_four_bandwidths_away_still_count_on_both_sides()
    {
        var reach = 4 * VolatilitySmile.ResidualBandwidth;

        (Svi with { Residuals = [new SmileResidual(reach, 0.02, 1)] }).ResidualCorrectionAt(0).ShouldBe(0.02, 1e-15);
        (Svi with { Residuals = [new SmileResidual(-reach, 0.02, 1)] }).ResidualCorrectionAt(0).ShouldBe(0.02, 1e-15);
    }

    [Fact]
    public void Neighbours_value_a_strike_without_its_own_quote()
    {
        var corrected = Svi with { Residuals = [new SmileResidual(-0.03, 0.01, 1), new SmileResidual(0, 0.05, 1), new SmileResidual(0.03, 0.01, 1)] };

        corrected.VolatilityFromNeighboursAt(Forward).ShouldBe(Math.Sqrt(Svi.TotalVarianceAt(0) / YearsToExpiry) + 0.01, 1e-12);
        corrected.VolatilityAt(Forward).ShouldBeGreaterThan(corrected.VolatilityFromNeighboursAt(Forward));
    }

    [Theory]
    [InlineData(0.0, 0.25)]
    [InlineData(60_000.0, 0.0)]
    public void Neighbours_give_no_volatility_without_a_strike_or_time(double strike, double years) =>
        double.IsNaN((Svi with { YearsToExpiry = years }).VolatilityFromNeighboursAt(strike)).ShouldBeTrue();

    [Fact]
    public void Neighbours_give_no_volatility_where_the_total_variance_or_the_corrected_volatility_is_not_positive()
    {
        double.IsNaN((Svi with { Level = -1 }).VolatilityFromNeighboursAt(Forward)).ShouldBeTrue();
        double.IsNaN((Svi with { Residuals = [new SmileResidual(0.01, -5, 1)] }).VolatilityFromNeighboursAt(Forward)).ShouldBeTrue();
    }

    [Fact]
    public void Precomputed_neighbour_corrections_match_the_direct_computation()
    {
        var residuals = new SmileResidual[] { new(-0.06, 0.01, 2), new(-0.03, -0.004, 1), new(0, 0.05, 3), new(0.03, 0.002, 1), new(0.07, -0.01, 2) };
        var direct = Svi with { Residuals = residuals, ResidualShrinkage = 0.7 };
        var precomputed = direct.WithCorrectionGrid(0.01);

        precomputed.CorrectionsFromNeighbours.Count.ShouldBe(residuals.Length);
        foreach (var residual in residuals)
        {
            var strike = Forward * Math.Exp(residual.LogMoneyness);
            precomputed.VolatilityFromNeighboursAt(strike).ShouldBe(direct.VolatilityFromNeighboursAt(strike), 1e-12);
        }

        var unquotedStrike = Forward * Math.Exp(0.015);
        precomputed.VolatilityFromNeighboursAt(unquotedStrike).ShouldBe(direct.VolatilityAt(unquotedStrike), 2e-4);
        precomputed.VolatilityFromNeighboursAt(Forward * Math.Exp(0.5)).ShouldBe(Math.Sqrt(Svi.TotalVarianceAt(0.5) / YearsToExpiry), 1e-12);
    }
}
