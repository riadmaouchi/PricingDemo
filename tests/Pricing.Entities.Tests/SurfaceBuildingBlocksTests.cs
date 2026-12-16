namespace Pricing.Entities.Tests;

public sealed class SurfaceBuildingBlocksTests
{
    [Fact]
    public void A_quoted_variance_is_free_inside_its_spread_and_costs_its_gap_outside_plus_a_small_pull_to_the_mid()
    {
        var quoted = new QuotedTotalVariance(0.1, 0.04, 0.05, 0.07, 2);

        quoted.OutsideTheSpread(0.05).ShouldBe(0);
        quoted.OutsideTheSpread(0.04).ShouldBe(0);
        quoted.OutsideTheSpread(0.07).ShouldBe(0);
        quoted.OutsideTheSpread(0.03).ShouldBe(0.01, 1e-15);
        quoted.OutsideTheSpread(0.09).ShouldBe(0.02, 1e-15);
        quoted.Cost(0.06).ShouldBe(2 * QuotedTotalVariance.PullTowardsMid * 0.01 * 0.01, 1e-18);
        quoted.Cost(0.09).ShouldBe(2 * ((0.02 * 0.02) + (QuotedTotalVariance.PullTowardsMid * 0.04 * 0.04)), 1e-15);
    }

    [Fact]
    public void Quoted_variances_take_the_spread_of_each_observation_and_the_mid_when_a_side_is_missing()
    {
        SmileObservation[] observations = [new(100, 0.5, 1), new(110, 0.6, 1), new(-5, 0.5, 1), new(120, 0.7, 1)];
        OptionImpliedVolatilities[] spreads = [new(0.4, 0.5, 0.6), new(0, 0.6, double.NaN), new(0.4, 0.5, 0.6), new(0.8, 0.7, 0.6)];

        var quoted = QuotedTotalVariance.Of(observations, spreads, 100, 0.25);

        quoted.Length.ShouldBe(3);
        quoted[0].ShouldBe(new QuotedTotalVariance(0, 0.4 * 0.4 * 0.25, 0.5 * 0.5 * 0.25, 0.6 * 0.6 * 0.25, SmileCalibration.TotalVarianceWeight(observations[0], 0.25)));
        (quoted[1].Bid, quoted[1].Ask).ShouldBe((0.6 * 0.6 * 0.25, 0.6 * 0.6 * 0.25));
        quoted[1].LogMoneyness.ShouldBe(Math.Log(1.1), 1e-15);
        (quoted[2].Bid, quoted[2].Ask).ShouldBe((0.7 * 0.7 * 0.25, 0.7 * 0.7 * 0.25));
        QuotedTotalVariance.Of(observations, null, 100, 0.25).ShouldAllBe(point => point.Bid == point.Mid && point.Ask == point.Mid);
    }

    [Fact]
    public void A_flat_total_variance_has_a_density_term_of_one_and_no_variance_has_none()
    {
        StaticArbitrageCheck.DurrlemanDensity(_ => 0.04, 0.3).ShouldBe(1, 1e-9);
        StaticArbitrageCheck.DurrlemanDensity(_ => 0, 0.3).ShouldBe(0);
    }

    [Fact]
    public void A_smile_dipping_far_too_sharply_is_reported_as_a_butterfly_where_it_is_quoted()
    {
        var dipping = new FunctionSurface((moneyness, years) => 0.04 * years * (1 - (0.9 * Math.Exp(-moneyness * moneyness / 0.02))));

        StaticArbitrageCheck.WhereQuoted(dipping, [(1.0, 0.04)]).ShouldContain(breach => breach.Kind == StaticArbitrageCheck.ButterflyArbitrage);
        StaticArbitrageCheck.Of(dipping, [-0.1, -0.05, 0, 0.05, 0.1], [1.0]).ShouldContain(breach => breach.Kind == StaticArbitrageCheck.ButterflyArbitrage);
        StaticArbitrageCheck.WhereQuoted(new FunctionSurface((_, years) => 0.04 * years), [(0.5, 0.02), (1.0, 0.04)]).ShouldBeEmpty();
    }

    [Fact]
    public void Black_inversion_stops_at_its_bounds()
    {
        NormalisedBlack.TotalVarianceOf(0.2, 0).ShouldBe(0);
        NormalisedBlack.TotalVarianceOf(0.2, 1).ShouldBe(16);
        NormalisedBlack.TotalVarianceOf(-0.2, Math.Exp(-0.2)).ShouldBe(16);
        NormalisedBlack.PutPrice(0.1, 0).ShouldBe(Math.Exp(0.1) - 1, 1e-15);
        NormalisedBlack.OutOfTheMoneyPrice(-0.1, 0.04).ShouldBe(NormalisedBlack.PutPrice(-0.1, 0.04));
        NormalisedBlack.OutOfTheMoneyPrice(0, 0.04).ShouldBe(NormalisedBlack.CallPrice(0, 0.04));
    }

    [Fact]
    public void Nelder_mead_without_iterations_returns_the_best_vertex_of_its_first_simplex_one_step_further()
    {
        static double Parabola(double[] point) => Math.Pow(point[0] - 1, 2);

        NelderMead.Minimise([0], Parabola, maximumIterations: 0, step: 0.5).ShouldBe([0.5]);
    }

    [Fact]
    public void Nelder_mead_reflects_the_worst_vertex_through_the_others_when_expanding_gains_nothing()
    {
        static double Parabola(double[] point) => Math.Pow(point[0] - 1, 2);

        NelderMead.Minimise([0], Parabola, maximumIterations: 1, step: 0.5).ShouldBe([1.0]);
    }

    [Fact]
    public void Nelder_mead_expands_twice_as_far_when_the_reflected_vertex_keeps_improving()
    {
        static double Parabola(double[] point) => Math.Pow(point[0] - 3, 2);

        NelderMead.Minimise([0], Parabola, maximumIterations: 1, step: 0.5).ShouldBe([1.5]);
    }

    [Fact]
    public void Nelder_mead_finds_the_minimum_of_a_shifted_bowl_and_stops_after_its_iterations()
    {
        static double Bowl(double[] point) => Math.Pow(point[0] - 3, 2) + (2 * Math.Pow(point[1] + 1, 2));

        var minimum = NelderMead.Minimise([0, 0], Bowl);
        var early = NelderMead.Minimise([0, 0], Bowl, maximumIterations: 2);

        minimum[0].ShouldBe(3, 1e-4);
        minimum[1].ShouldBe(-1, 1e-4);
        Bowl(early).ShouldBeGreaterThan(Bowl(minimum) + 0.1);
    }

    [Fact]
    public void An_expiry_with_no_admissible_curvature_keeps_the_previous_shape_scaled_to_its_variance()
    {
        CalibratedExpiry[] expiries = [new(0.25, 100, 0.04, []), new(0.5, 100, 0.04, [])];

        var surface = SurfaceCalibration.Fit(expiries).ShouldNotBeNull();

        surface.Slices[1].Correlation.ShouldBe(surface.Slices[0].Correlation);
        surface.Slices[1].Curvature.ShouldBe(surface.Slices[0].Curvature, 1e-12);
        StaticArbitrageCheck.WhereQuoted(surface, [(0.25, 0.04), (0.5, 0.04)]).ShouldBeEmpty();
    }

    [Fact]
    public void The_density_term_matches_its_closed_form_on_a_line_and_on_a_parabola()
    {
        StaticArbitrageCheck.DurrlemanDensity(moneyness => 0.04 + (0.1 * moneyness), 0.2).ShouldBe(Math.Pow(1 - (0.2 * 0.1 / (2 * 0.06)), 2) - (0.01 / 4 * ((1 / 0.06) + 0.25)), 1e-6);
        StaticArbitrageCheck.DurrlemanDensity(moneyness => 0.04 + (moneyness * moneyness), 0.1).ShouldBe(Math.Pow(1 - (0.1 * 0.2 / (2 * 0.05)), 2) - (0.04 / 4 * ((1 / 0.05) + 0.25)) + 1, 1e-4);
    }

    [Fact]
    public void Reported_breaches_carry_how_far_the_surface_goes_wrong()
    {
        var falling = new FunctionSurface((_, years) => years < 0.75 ? 0.06 : 0.04);
        var dipping = new FunctionSurface((moneyness, years) => 0.04 * years * (1 - (0.9 * Math.Exp(-moneyness * moneyness / 0.02))));

        StaticArbitrageCheck.Of(falling, [0.0], [0.5, 1.0]).ShouldHaveSingleItem().Breach.ShouldBe(0.02, 1e-12);
        StaticArbitrageCheck.WhereQuoted(falling, [(0.5, 0.06), (1.0, 0.04)]).ShouldAllBe(breach => breach.Kind == StaticArbitrageCheck.CalendarArbitrage && Math.Abs(breach.Breach - 0.02) < 1e-12);
        StaticArbitrageCheck.WhereQuoted(dipping, [(1.0, 0.04)]).ShouldAllBe(breach => breach.Breach > 0);
        StaticArbitrageCheck.Of(dipping, [-0.1, 0.1], [1.0]).ShouldAllBe(breach => breach.Breach > 0);
    }

    [Fact]
    public void The_quoted_grid_spans_six_standard_deviations_on_each_side_in_quarters()
    {
        StaticArbitrageCheck.StandardDeviations.Count.ShouldBe(49);
        StaticArbitrageCheck.StandardDeviations[0].ShouldBe(-6);
        StaticArbitrageCheck.StandardDeviations[1].ShouldBe(-5.75);
        StaticArbitrageCheck.StandardDeviations[^1].ShouldBe(6);
    }

    [Fact]
    public void An_essvi_slice_gives_its_closed_form_variance_and_nothing_without_variance()
    {
        var slice = new SurfaceSlice(0.5, 0.04, -0.5, 0.2);
        var scaled = 0.2 / 0.04 * 0.1;

        VolatilitySurface.TotalVariance(0.1, slice).ShouldBe(0.04 / 2 * (1 + (-0.5 * scaled) + Math.Sqrt(Math.Pow(scaled - 0.5, 2) + 1 - 0.25)), 1e-15);
        VolatilitySurface.TotalVariance(0.1, slice with { AtTheMoneyTotalVariance = 0 }).ShouldBe(0);
    }

    [Fact]
    public void The_butterfly_bound_on_curvature_binds_through_its_own_term_when_the_variance_is_large()
    {
        VolatilitySurface.CurvatureBounds(5, -0.5, null).Highest.ShouldBe(4 / 1.5, 1e-15);
        VolatilitySurface.CurvatureBounds(5, 0.5, null).Highest.ShouldBe(4 / 1.5, 1e-15);
    }

    [Fact]
    public void A_surface_without_slices_or_asked_out_of_range_answers_nothing()
    {
        var empty = new VolatilitySurface([], 0);
        var surface = new VolatilitySurface([new SurfaceSlice(0.25, 0.02, -0.3, 0.1)], 0);

        empty.SliceAt(0.5).ShouldBe(default);
        surface.SliceAt(0).ShouldBe(default);
        surface.SliceAt(-1).ShouldBe(default);
        double.IsNaN(surface.VolatilityAt(100, 0, 0.25)).ShouldBeTrue();
        double.IsNaN(surface.VolatilityAt(100, 100, 0)).ShouldBeTrue();
        surface.VolatilityAt(100, 100, 0.25).ShouldBe(Math.Sqrt(0.02 / 0.25), 1e-12);
    }

    [Fact]
    public void Between_two_slices_without_curvature_the_correlation_is_zero()
    {
        var flat = new VolatilitySurface([new SurfaceSlice(0.25, 0.02, -0.3, 0), new SurfaceSlice(0.5, 0.04, 0.4, 0)], 0);

        flat.SliceAt(0.375).Correlation.ShouldBe(0);
        flat.SliceAt(0.375).Curvature.ShouldBe(0);
    }

    [Fact]
    public void Calibration_reports_the_root_mean_square_volatility_gap_and_ignores_expiries_without_time_or_variance()
    {
        var market = new VolatilitySurface([new SurfaceSlice(0.25, 0.02, -0.3, 0.1), new SurfaceSlice(0.5, 0.04, -0.3, 0.15)], 0);
        SmileObservation[] ObservationsAt(double years) =>
            [.. new[] { 90.0, 100.0, 110.0 }.Select(strike => new SmileObservation(strike, market.VolatilityAt(strike, 100, years) + 0.01, 1))];

        var fitted = SurfaceCalibration.Fit(
        [
            new CalibratedExpiry(0.25, 100, 0.02, [.. ObservationsAt(0.25), new SmileObservation(95, 0, 1), new SmileObservation(0, 0.5, 1)]),
            new CalibratedExpiry(0.5, 100, 0.04, ObservationsAt(0.5)),
            new CalibratedExpiry(0, 100, 0.03, ObservationsAt(0.25)),
            new CalibratedExpiry(0.75, 100, 0, ObservationsAt(0.5)),
        ]).ShouldNotBeNull();

        fitted.Slices.Count.ShouldBe(2);
        var gaps = new[] { 0.25, 0.5 }.SelectMany(years => ObservationsAt(years).Select(observation => fitted.VolatilityAt(observation.Strike, 100, years) - observation.Volatility)).ToArray();
        fitted.RootMeanSquareError.ShouldBe(Math.Sqrt(gaps.Average(gap => gap * gap)), 1e-12);
        SurfaceCalibration.Fit([new CalibratedExpiry(0.25, 100, 0.02, []), new CalibratedExpiry(0.5, 100, 0.04, [])]).ShouldNotBeNull().RootMeanSquareError.ShouldBe(0);
    }

    [Fact]
    public void Spreads_shorter_than_the_observations_leave_the_rest_at_their_mid_and_unusable_observations_are_dropped()
    {
        SmileObservation[] observations = [new(100, 0.5, 1), new(110, 0.6, 1), new(120, 0, 1), new(130, 0.5, 0)];

        var quoted = QuotedTotalVariance.Of(observations, [new OptionImpliedVolatilities(0.4, 0.5, 0.6)], 100, 0.25);

        quoted.Length.ShouldBe(2);
        quoted[0].Bid.ShouldBe(0.4 * 0.4 * 0.25, 1e-15);
        (quoted[1].Bid, quoted[1].Ask).ShouldBe((quoted[1].Mid, quoted[1].Mid));
    }

    [Fact]
    public void Nelder_mead_reaches_the_valley_floor_of_rosenbrock()
    {
        static double Rosenbrock(double[] point) => Math.Pow(1 - point[0], 2) + (100 * Math.Pow(point[1] - (point[0] * point[0]), 2));

        var minimum = NelderMead.Minimise([-1.2, 1], Rosenbrock, 2_000);

        minimum[0].ShouldBe(1, 1e-3);
        minimum[1].ShouldBe(1, 2e-3);
    }

    [Fact]
    public void A_surface_without_variance_and_a_fall_no_larger_than_the_tolerance_raise_no_arbitrage()
    {
        var none = new FunctionSurface((_, _) => 0);
        var withinTolerance = new FunctionSurface((_, years) => years < 0.75 ? 1e-10 : 0);

        StaticArbitrageCheck.Of(none, [-0.1, 0, 0.1], [0.5, 1.0]).ShouldBeEmpty();
        StaticArbitrageCheck.WhereQuoted(none, [(0.5, 0.02), (1.0, 0.04)]).ShouldBeEmpty();
        StaticArbitrageCheck.Of(withinTolerance, [0.0], [0.5, 1.0]).ShouldBeEmpty();
        StaticArbitrageCheck.WhereQuoted(withinTolerance, [(0.5, 0.02), (1.0, 0.04)]).ShouldBeEmpty();
    }

    [Fact]
    public void A_strike_at_zero_is_dropped_and_a_zero_ask_falls_back_to_the_mid()
    {
        SmileObservation[] observations = [new(0, 0.5, 1), new(100, 0.5, 1)];
        OptionImpliedVolatilities[] spreads = [new(0.4, 0.5, 0.6), new(0.4, 0.5, 0)];

        var quoted = QuotedTotalVariance.Of(observations, spreads, 100, 0.25).ShouldHaveSingleItem();

        quoted.LogMoneyness.ShouldBe(0);
        quoted.Ask.ShouldBe(quoted.Mid);
        quoted.Bid.ShouldBe(0.4 * 0.4 * 0.25, 1e-15);
    }

    private sealed class FunctionSurface(Func<double, double, double> totalVariance) : ITotalVarianceSurface
    {
        public double TotalVarianceAt(double logMoneyness, double yearsToExpiry) => totalVariance(logMoneyness, yearsToExpiry);
    }
}
