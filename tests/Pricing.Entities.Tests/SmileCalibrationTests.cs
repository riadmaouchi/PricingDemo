namespace Pricing.Entities.Tests;

public sealed class SmileCalibrationTests
{
    private const double Forward = 60_000;
    private const double YearsToExpiry = 29.0 / 365;
    private static readonly VolatilitySmile BitcoinDecember = new(0.0025, 0.12, -0.35, 0.02, 0.15, Forward, YearsToExpiry, 0);
    private static readonly double[] Strikes = [30_000, 40_000, 45_000, 50_000, 55_000, 60_000, 65_000, 70_000, 80_000, 100_000, 120_000, 150_000];

    private static SmileObservation[] ObservedFrom(VolatilitySmile smile) =>
        [.. Strikes.Select(strike => new SmileObservation(strike, smile.VolatilityAt(strike), 1))];

    [Fact]
    public void Recovers_the_smile_the_market_is_quoting()
    {
        var fitted = SmileCalibration.Fit(ObservedFrom(BitcoinDecember), Forward, YearsToExpiry).ShouldNotBeNull();

        foreach (var strike in Strikes)
        {
            fitted.VolatilityAt(strike).ShouldBe(BitcoinDecember.VolatilityAt(strike), 0.002);
        }

        fitted.RootMeanSquareError.ShouldBeLessThan(0.002);
    }

    [Fact]
    public void A_flat_market_gives_a_flat_smile()
    {
        var flat = Strikes.Select(strike => new SmileObservation(strike, 0.5, 1)).ToArray();

        var fitted = SmileCalibration.Fit(flat, Forward, YearsToExpiry).ShouldNotBeNull();

        fitted.VolatilityAt(35_000).ShouldBe(0.5, 0.002);
        fitted.VolatilityAt(140_000).ShouldBe(0.5, 0.002);
    }

    [Fact]
    public void Quotes_with_a_wide_spread_weigh_less_than_tight_ones()
    {
        var observations = ObservedFrom(BitcoinDecember);
        var noisyWing = Array.FindIndex(observations, observation => observation.Strike == 150_000);
        observations[noisyWing] = observations[noisyWing] with { Volatility = observations[noisyWing].Volatility + 0.3, Weight = 0.001 };

        var fitted = SmileCalibration.Fit(observations, Forward, YearsToExpiry).ShouldNotBeNull();

        fitted.VolatilityAt(60_000).ShouldBe(BitcoinDecember.VolatilityAt(60_000), 0.003);
    }

    [Fact]
    public void Starting_from_the_previous_smile_lands_on_the_same_fit()
    {
        var observations = ObservedFrom(BitcoinDecember);
        var cold = SmileCalibration.Fit(observations, Forward, YearsToExpiry).ShouldNotBeNull();

        var warm = SmileCalibration.Fit(observations, Forward, YearsToExpiry, cold).ShouldNotBeNull();

        warm.VolatilityAt(45_000).ShouldBe(cold.VolatilityAt(45_000), 0.001);
    }

    [Fact]
    public void Never_gives_a_negative_total_variance()
    {
        var fitted = SmileCalibration.Fit(ObservedFrom(BitcoinDecember), Forward, YearsToExpiry).ShouldNotBeNull();

        for (var logMoneyness = -3.0; logMoneyness <= 3.0; logMoneyness += 0.05)
        {
            fitted.TotalVarianceAt(logMoneyness).ShouldBeGreaterThanOrEqualTo(-1e-12);
        }
    }

    [Fact]
    public void Too_few_quotes_leave_the_chain_on_its_calibrated_volatility()
    {
        var observations = ObservedFrom(BitcoinDecember)[..(SmileCalibration.MinimumObservations - 1)];

        SmileCalibration.Fit(observations, Forward, YearsToExpiry).ShouldBeNull();
        SmileCalibration.Fit(ObservedFrom(BitcoinDecember), Forward, yearsToExpiry: 0).ShouldBeNull();
    }

    [Fact]
    public void Follows_a_local_shape_the_svi_curve_cannot_draw_where_the_market_is_liquid()
    {
        double Bumped(double strike) => BitcoinDecember.VolatilityAt(strike) + (strike is >= 60_000 and <= 70_000 ? 0.01 : 0);
        var observations = Strikes.Select(strike => new SmileObservation(strike, Bumped(strike), 100)).ToArray();

        var fitted = SmileCalibration.Fit(observations, Forward, YearsToExpiry).ShouldNotBeNull();

        fitted.VolatilityAt(65_000).ShouldBe(Bumped(65_000), 0.004);
        fitted.VolatilityAt(60_000).ShouldBe(Bumped(60_000), 0.004);
    }

    [Fact]
    public void One_strike_quoted_far_from_its_neighbours_is_not_absorbed_by_the_smile()
    {
        double[] denseStrikes = [.. Enumerable.Range(0, 25).Select(index => 48_000 + (index * 1_000.0))];
        var observations = denseStrikes.Select(strike => new SmileObservation(strike, BitcoinDecember.VolatilityAt(strike), 100)).ToArray();
        var outlier = Array.FindIndex(observations, observation => observation.Strike == 60_000);
        observations[outlier] = observations[outlier] with { Volatility = observations[outlier].Volatility + 0.03 };

        var fitted = SmileCalibration.Fit(observations, Forward, YearsToExpiry).ShouldNotBeNull();

        (fitted.VolatilityAt(60_000) - BitcoinDecember.VolatilityAt(60_000)).ShouldBeLessThan(0.015);
    }

    [Fact]
    public void Far_from_every_quote_the_correction_fades_back_to_the_svi_curve()
    {
        var fitted = SmileCalibration.Fit(ObservedFrom(BitcoinDecember), Forward, YearsToExpiry).ShouldNotBeNull();

        fitted.ResidualCorrectionAt(Math.Log(400_000 / Forward)).ShouldBe(0, 1e-9);
    }

    [Theory]
    [InlineData(9)]
    [InlineData(10)]
    [InlineData(11)]
    [InlineData(13)]
    public void Reproduces_an_exact_svi_market_whatever_the_number_of_quoted_strikes(int strikeCount)
    {
        var strikes = Enumerable.Range(0, strikeCount).Select(index => 30_000 + (index * 120_000.0 / (strikeCount - 1))).ToArray();
        var observations = strikes.Select((strike, index) => new SmileObservation(strike, BitcoinDecember.VolatilityAt(strike), 1 + (index % 3))).ToArray();

        var fitted = SmileCalibration.Fit(observations, Forward, YearsToExpiry).ShouldNotBeNull();

        foreach (var strike in strikes)
        {
            Math.Sqrt(fitted.TotalVarianceAt(Math.Log(strike / Forward)) / YearsToExpiry).ShouldBe(BitcoinDecember.VolatilityAt(strike), 2e-4);
        }

        fitted.RootMeanSquareError.ShouldBeLessThan(2e-4);
    }

    [Fact]
    public void The_svi_curve_alone_reproduces_an_exact_svi_market()
    {
        var fitted = SmileCalibration.Fit(ObservedFrom(BitcoinDecember), Forward, YearsToExpiry).ShouldNotBeNull();

        fitted.Residuals.ShouldAllBe(residual => Math.Abs(residual.Volatility) < 2e-4);
        foreach (var strike in Strikes)
        {
            Math.Sqrt(fitted.TotalVarianceAt(Math.Log(strike / Forward)) / YearsToExpiry).ShouldBe(BitcoinDecember.VolatilityAt(strike), 2e-4);
        }
    }

    [Fact]
    public void Keeps_one_sorted_residual_per_usable_quote_with_half_the_median_weight_as_shrinkage()
    {
        var observations = ObservedFrom(BitcoinDecember).Reverse().Select((observation, index) => observation with { Weight = index + 1 }).ToArray();

        var fitted = SmileCalibration.Fit(observations, Forward, YearsToExpiry).ShouldNotBeNull();

        fitted.Residuals.Count.ShouldBe(Strikes.Length);
        fitted.Residuals.Select(residual => residual.LogMoneyness).ShouldBeInOrder();
        fitted.Residuals[0].LogMoneyness.ShouldBe(Math.Log(30_000 / Forward), 1e-12);
        fitted.ResidualShrinkage.ShouldBe(0.5 * 7, 1e-12);
        fitted.CorrectionGridStep.ShouldBe(VolatilitySmile.ResidualBandwidth / 4, 1e-15);
    }

    [Fact]
    public void Reports_the_root_mean_square_error_in_volatility_points()
    {
        var observations = ObservedFrom(BitcoinDecember);
        observations[3] = observations[3] with { Volatility = observations[3].Volatility + 0.05 };

        var fitted = SmileCalibration.Fit(observations, Forward, YearsToExpiry).ShouldNotBeNull();

        var expected = Math.Sqrt(observations.Average(observation => Math.Pow(fitted.VolatilityAt(observation.Strike) - observation.Volatility, 2)));
        fitted.RootMeanSquareError.ShouldBe(expected, 1e-12);
        fitted.RootMeanSquareError.ShouldBeGreaterThan(0);
    }

    [Fact]
    public void Unusable_quotes_do_not_count_towards_the_minimum()
    {
        var usable = ObservedFrom(BitcoinDecember)[..(SmileCalibration.MinimumObservations - 1)];
        SmileObservation[] unusable =
        [
            new(0, 0.5, 1),
            new(-10, 0.5, 1),
            new(50_000, double.NaN, 1),
            new(50_000, 0, 1),
            new(50_000, -0.5, 1),
            new(50_000, 0.5, 0),
            new(50_000, 0.5, -1),
            new(50_000, double.PositiveInfinity, 1),
        ];

        SmileCalibration.Fit([.. usable, .. unusable], Forward, YearsToExpiry).ShouldBeNull();
        SmileCalibration.Fit(ObservedFrom(BitcoinDecember).AsSpan(0, SmileCalibration.MinimumObservations), Forward, YearsToExpiry).ShouldNotBeNull();
    }

    [Theory]
    [InlineData(0.0, 0.08)]
    [InlineData(-60_000.0, 0.08)]
    [InlineData(double.NaN, 0.08)]
    [InlineData(60_000.0, -0.08)]
    [InlineData(60_000.0, double.NaN)]
    public void Needs_a_forward_and_time_to_expiry(double forward, double years) =>
        SmileCalibration.Fit(ObservedFrom(BitcoinDecember), forward, years).ShouldBeNull();

    [Fact]
    public void Tight_quotes_pull_the_fit_harder_than_wide_ones_in_volatility_points()
    {
        var observations = ObservedFrom(BitcoinDecember);
        var tight = Array.FindIndex(observations, observation => observation.Strike == 60_000);
        observations[tight] = observations[tight] with { Volatility = observations[tight].Volatility + 0.01, Weight = 1_000 };

        var fitted = SmileCalibration.Fit(observations, Forward, YearsToExpiry).ShouldNotBeNull();

        Math.Sqrt(fitted.TotalVarianceAt(Math.Log(60_000 / Forward)) / YearsToExpiry).ShouldBeGreaterThan(BitcoinDecember.VolatilityAt(60_000) + 0.008);
    }

    [Fact]
    public void Quotes_all_on_one_strike_give_a_flat_smile_at_their_average()
    {
        var observations = Enumerable.Range(0, 6).Select(index => new SmileObservation(60_000, 0.48 + (index * 0.004), 1)).ToArray();

        var fitted = SmileCalibration.Fit(observations, Forward, YearsToExpiry).ShouldNotBeNull();

        fitted.WingSlope.ShouldBe(0);
        Math.Sqrt(fitted.TotalVarianceAt(-1) / YearsToExpiry).ShouldBe(Math.Sqrt(fitted.TotalVarianceAt(1) / YearsToExpiry), 1e-12);
    }

    [Fact]
    public void A_one_sided_skew_keeps_the_wings_steeper_than_the_tilt_and_the_variance_positive()
    {
        var observations = Strikes.Select(strike => new SmileObservation(strike, Math.Sqrt(Math.Max(0.02 - (0.05 * Math.Log(strike / Forward)), 0.0004) / YearsToExpiry), 1)).ToArray();

        var fitted = SmileCalibration.Fit(observations, Forward, YearsToExpiry).ShouldNotBeNull();

        Math.Abs(fitted.Skew).ShouldBeLessThanOrEqualTo(0.999 + 1e-12);
        for (var logMoneyness = -4.0; logMoneyness <= 4.0; logMoneyness += 0.01)
        {
            fitted.TotalVarianceAt(logMoneyness).ShouldBeGreaterThanOrEqualTo(-1e-12);
        }
    }

    [Fact]
    public void Weights_are_converted_so_that_errors_count_in_volatility_points()
    {
        var observation = new SmileObservation(60_000, 0.5, 4);

        SmileCalibration.TotalVarianceWeight(observation, 0.25).ShouldBe(4 / Math.Pow(2 * 0.5 * 0.25, 2), 1e-12);
    }

    [Fact]
    public void An_isolated_outlier_barely_moves_the_smile_of_its_neighbours()
    {
        double[] denseStrikes = [.. Enumerable.Range(0, 25).Select(index => 48_000 + (index * 1_000.0))];
        var observations = denseStrikes.Select(strike => new SmileObservation(strike, BitcoinDecember.VolatilityAt(strike), 100)).ToArray();
        var outlier = Array.FindIndex(observations, observation => observation.Strike == 60_000);
        observations[outlier] = observations[outlier] with { Volatility = observations[outlier].Volatility + 0.04 };

        var fitted = SmileCalibration.Fit(observations, Forward, YearsToExpiry).ShouldNotBeNull();

        fitted.VolatilityFromNeighboursAt(60_000).ShouldBe(BitcoinDecember.VolatilityAt(60_000), 0.002);
        fitted.VolatilityFromNeighboursAt(62_000).ShouldBe(BitcoinDecember.VolatilityAt(62_000), 0.002);
    }

    [Theory]
    [InlineData(0.0, 1.0)]
    [InlineData(0.006, 0.5)]
    [InlineData(-0.012, 0.2)]
    public void Residuals_beyond_three_scales_lose_their_weight_like_a_cauchy_law(double residual, double factor) =>
        SmileCalibration.OutlierWeightFactor(residual, residualScale: 0.002).ShouldBe(factor, 1e-12);

    [Fact]
    public void The_residual_shrinkage_is_half_the_median_weight_of_the_quotes_whatever_their_order()
    {
        double[] weights = [9, 1, 8, 2, 7, 3, 6];
        SmileObservation[] observations =
        [
            .. weights.Select((weight, index) =>
            {
                var strike = 50_000 + (index * 2_500);
                var logMoneyness = Math.Log(strike / 60_000.0);
                return new SmileObservation(strike, 0.5 + (0.3 * logMoneyness * logMoneyness), weight);
            }),
        ];

        var smile = SmileCalibration.Fit(observations, 60_000, 0.25).ShouldNotBeNull();

        smile.ResidualShrinkage.ShouldBe(6 * 0.5);
    }
}
