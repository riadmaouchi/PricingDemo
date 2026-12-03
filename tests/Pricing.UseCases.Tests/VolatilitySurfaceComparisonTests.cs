using Pricing.Entities;

namespace Pricing.UseCases.Tests;

public sealed class VolatilitySurfaceComparisonTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 1, 14, 0, 0, TimeSpan.Zero);
    private static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(2);

    private static ExpirySmile SmileOf(int expiryDays, double atTheMoneyVolatility, DateTimeOffset valuedAt, double skew = -0.3)
    {
        var years = expiryDays / 365.0;
        const double forward = 60_000;
        var smile = new VolatilitySmile(atTheMoneyVolatility * atTheMoneyVolatility * years * 0.8, 0.1 * years, skew, 0, 0.2, forward, years, 0);
        SmileObservation[] observations =
        [
            .. Enumerable.Range(-6, 13)
                .Select(step => forward * Math.Exp(step * 0.05))
                .Select(strike => new SmileObservation(strike, Math.Sqrt(smile.TotalVarianceAt(Math.Log(strike / forward)) / years) + 0.002, 1)),
        ];
        return new ExpirySmile(DateOnly.FromDateTime(Now.UtcDateTime).AddDays(expiryDays), valuedAt, forward, smile, observations);
    }

    [Fact]
    public void Smiles_of_several_expiries_give_a_surface_close_to_the_market_and_free_of_calendar_arbitrage()
    {
        var comparison = new VolatilitySurfaceComparison(Lifetime);
        foreach (var (days, volatility) in new[] { (7, 0.55), (30, 0.50), (90, 0.48), (180, 0.47) })
        {
            comparison.Record(SmileOf(days, volatility, Now));
        }

        var result = comparison.Compare(Now).ShouldNotBeNull();

        result.Expiries.ShouldBe(4);
        result.StaticArbitragesOfTheSurface.ShouldBe(0);
        result.SurfaceVolatilityError.ShouldBeLessThan(0.05);
        result.SmilesVolatilityError.ShouldBe(0.002, 1e-6);
        result.ByExpiry.Count.ShouldBe(4);
        result.ByExpiry.ShouldAllBe(expiry => expiry.SmileVolatilityError > 0.0019 && expiry.SmileVolatilityError < 0.0021);
        result.ByExpiry.Select(expiry => expiry.YearsToExpiry).ShouldBeInOrder();
    }

    [Fact]
    public void Smiles_whose_variance_falls_with_maturity_count_as_calendar_arbitrages()
    {
        ExpirySmile[] crossing = [SmileOf(30, 0.80, Now), SmileOf(31, 0.30, Now)];

        VolatilitySurfaceComparison.CalendarArbitragesBetween(crossing).ShouldBeGreaterThan(0);
        VolatilitySurfaceComparison.CalendarArbitragesBetween([SmileOf(30, 0.30, Now), SmileOf(60, 0.30, Now)]).ShouldBe(0);
    }

    [Fact]
    public void An_older_smile_never_replaces_a_newer_one_and_a_silent_expiry_is_forgotten()
    {
        var comparison = new VolatilitySurfaceComparison(Lifetime);
        comparison.Record(SmileOf(30, 0.50, Now));
        comparison.Record(SmileOf(30, 0.90, Now.AddSeconds(-5)));
        comparison.Record(SmileOf(90, 0.48, Now.AddMinutes(-3)));

        comparison.Compare(Now).ShouldBeNull();

        comparison.Record(SmileOf(90, 0.48, Now));
        var result = comparison.Compare(Now).ShouldNotBeNull();
        result.Surface.AtTheMoneyTotalVarianceAt(30 / 365.0).ShouldBe(SmileOf(30, 0.50, Now).Smile.TotalVarianceAt(0), 1e-9);
    }

    [Fact]
    public void A_longer_expiry_offered_below_the_bid_of_a_shorter_one_on_the_same_strike_is_an_executable_calendar_arbitrage()
    {
        var shorter = SmileOf(7, 0.50, Now);
        var longer = SmileOf(30, 0.50, Now);
        var cheapLonger = longer with { Spreads = [.. longer.Observations.Select(_ => new OptionImpliedVolatilities(0.05, 0.06, 0.07))] };
        var fairShorter = shorter with { Spreads = [.. shorter.Observations.Select(observation => new OptionImpliedVolatilities(observation.Volatility - 0.01, observation.Volatility, observation.Volatility + 0.01))] };
        var fairLonger = longer with { Spreads = [.. longer.Observations.Select(observation => new OptionImpliedVolatilities(observation.Volatility - 0.01, observation.Volatility, observation.Volatility + 0.01))] };

        VolatilitySurfaceComparison.ExecutableCalendarArbitragesBetween([fairShorter, cheapLonger]).ShouldBe(longer.Observations.Count);
        VolatilitySurfaceComparison.ExecutableCalendarArbitragesBetween([fairShorter, fairLonger]).ShouldBe(0);
        VolatilitySurfaceComparison.ExecutableCalendarArbitragesBetween([shorter, longer]).ShouldBe(0);
    }

    private static ExpirySmile WithSpread(ExpirySmile smile, double halfWidth) =>
        smile with { Spreads = [.. smile.Observations.Select(observation => new OptionImpliedVolatilities(observation.Volatility - halfWidth, observation.Volatility, observation.Volatility + halfWidth))] };

    [Fact]
    public void A_model_inside_every_spread_is_never_outside_and_a_model_above_it_is_outside_by_exactly_the_gap()
    {
        var smile = WithSpread(SmileOf(30, 0.5, Now), 0.01);
        var years = smile.Smile.YearsToExpiry;

        var inside = VolatilitySurfaceComparison.AgainstTheSpread([smile], (moneyness, _) => smile.Smile.TotalVarianceAt(moneyness));
        var above = VolatilitySurfaceComparison.AgainstTheSpread([smile], (moneyness, _) => Math.Pow(Math.Sqrt(smile.Smile.TotalVarianceAt(moneyness) / years) + 0.002 + 0.01 + 0.03, 2) * years);

        inside.ShouldBe((0, 1));
        above.ShareWithinTheSpread.ShouldBe(0);
        above.OutsideTheSpread.ShouldBe(0.03, 1e-9);
        VolatilitySurfaceComparison.AgainstTheSpread([], (_, _) => 0).ShouldBe((0, 1));
    }

    [Fact]
    public void Every_candidate_is_measured_on_every_expiry_and_today_s_smiles_reproduce_their_own_error()
    {
        var clock = new Microsoft.Extensions.Time.Testing.FakeTimeProvider(Now);
        var comparison = new VolatilitySurfaceComparison(Lifetime, clock);
        foreach (var (days, volatility) in new[] { (7, 0.55), (30, 0.50), (90, 0.48) })
        {
            comparison.Record(WithSpread(SmileOf(days, volatility, Now), 0.01));
        }

        var result = comparison.Compare(Now).ShouldNotBeNull();

        result.Candidates.Select(candidate => candidate.Model).ShouldBe(["smiles valuing today", "eSSVI"]);
        result.Candidates.ShouldAllBe(candidate => candidate.ErrorByExpiry.Count == 3 && candidate.Calibration == TimeSpan.Zero);
        var smiles = result.Candidates[0];
        smiles.VolatilityError.ShouldBe(0.002, 1e-6);
        smiles.ErrorByExpiry.ShouldAllBe(error => Math.Abs(error - 0.002) < 1e-6);
        smiles.ShareWithinTheSpread.ShouldBe(1);
        smiles.OutsideTheSpread.ShouldBe(0);
        smiles.StaticArbitrages.ShouldBe(0);
        result.Candidates[1].VolatilityError.ShouldBe(result.SurfaceVolatilityError, 1e-12);
        result.ExecutableCalendarArbitrages.ShouldBe(0);
        result.ByExpiry.Select(expiry => expiry.ExpiryDate).ShouldBe([.. new[] { 7, 30, 90 }.Select(days => DateOnly.FromDateTime(Now.UtcDateTime).AddDays(days))]);
    }

    [Fact]
    public void Today_s_smiles_read_as_a_surface_scale_before_the_first_expiry_interpolate_between_and_scale_after_the_last()
    {
        var comparison = new VolatilitySurfaceComparison(Lifetime);
        var near = SmileOf(7, 0.55, Now);
        var far = SmileOf(30, 0.50, Now);
        comparison.Record(near);
        comparison.Record(far);
        var surface = new SmilesAsASurface([near, far]);
        var nearYears = near.Smile.YearsToExpiry;
        var farYears = far.Smile.YearsToExpiry;

        surface.TotalVarianceAt(0.1, nearYears / 2).ShouldBe(near.Smile.TotalVarianceAt(0.1) / 2, 1e-12);
        surface.TotalVarianceAt(0.1, (nearYears + farYears) / 2).ShouldBe((near.Smile.TotalVarianceAt(0.1) + far.Smile.TotalVarianceAt(0.1)) / 2, 1e-12);
        surface.TotalVarianceAt(0.1, farYears * 2).ShouldBe(far.Smile.TotalVarianceAt(0.1) * 2, 1e-12);
    }

    [Fact]
    public void Quotes_without_a_positive_bid_and_ask_never_count_as_an_executable_arbitrage()
    {
        var shorter = SmileOf(7, 0.50, Now);
        var longer = SmileOf(30, 0.50, Now);
        var noBid = longer with { Spreads = [.. longer.Observations.Select(_ => new OptionImpliedVolatilities(0, 0.01, 0.02))] };
        var noAsk = longer with { Spreads = [.. longer.Observations.Select(_ => new OptionImpliedVolatilities(0.01, 0.01, 0))] };
        var fairShorter = WithSpread(shorter, 0.01);

        VolatilitySurfaceComparison.ExecutableCalendarArbitragesBetween([fairShorter, noBid]).ShouldBe(0);
        VolatilitySurfaceComparison.ExecutableCalendarArbitragesBetween([fairShorter, noAsk]).ShouldBe(0);
        VolatilitySurfaceComparison.ExecutableCalendarArbitragesBetween([fairShorter]).ShouldBe(0);
    }

    [Fact]
    public void A_model_below_the_bid_is_outside_by_exactly_the_gap()
    {
        var smile = WithSpread(SmileOf(30, 0.5, Now), 0.01);
        var years = smile.Smile.YearsToExpiry;

        var below = VolatilitySurfaceComparison.AgainstTheSpread([smile], (moneyness, _) => Math.Pow(Math.Sqrt(smile.Smile.TotalVarianceAt(moneyness) / years) + 0.002 - 0.01 - 0.02, 2) * years);

        below.OutsideTheSpread.ShouldBe(0.02, 1e-9);
        below.ShareWithinTheSpread.ShouldBe(0);
    }

    [Fact]
    public void Spreads_shorter_than_the_observations_only_compare_the_strikes_they_cover()
    {
        var shorter = WithSpread(SmileOf(7, 0.50, Now), 0.01);
        var longer = SmileOf(30, 0.50, Now);
        var oneCheapStrike = longer with { Spreads = [new OptionImpliedVolatilities(0.01, 0.015, 0.02)] };

        VolatilitySurfaceComparison.ExecutableCalendarArbitragesBetween([shorter, oneCheapStrike]).ShouldBe(1);
    }

    [Fact]
    public void A_smile_valued_at_the_same_instant_never_replaces_the_one_kept_and_one_exactly_at_its_lifetime_is_kept()
    {
        var comparison = new VolatilitySurfaceComparison(Lifetime);
        comparison.Record(SmileOf(30, 0.50, Now));
        comparison.Record(SmileOf(30, 0.90, Now));
        comparison.Record(SmileOf(90, 0.48, Now - Lifetime));

        var result = comparison.Compare(Now).ShouldNotBeNull();

        result.Expiries.ShouldBe(2);
        result.Surface.AtTheMoneyTotalVarianceAt(30 / 365.0).ShouldBe(SmileOf(30, 0.50, Now).Smile.TotalVarianceAt(0), 1e-9);
    }

    [Fact]
    public void Today_s_smiles_read_exactly_at_a_listed_expiry_give_that_expiry_s_smile()
    {
        var near = SmileOf(7, 0.55, Now);
        var far = SmileOf(30, 0.50, Now);
        var surface = new SmilesAsASurface([near, far]);

        surface.TotalVarianceAt(0.1, near.Smile.YearsToExpiry).ShouldBe(near.Smile.TotalVarianceAt(0.1), 1e-15);
        surface.TotalVarianceAt(0.1, far.Smile.YearsToExpiry).ShouldBe(far.Smile.TotalVarianceAt(0.1), 1e-15);
    }

    [Fact]
    public void Smiles_without_observations_have_no_error_at_all()
    {
        var comparison = new VolatilitySurfaceComparison(Lifetime);
        comparison.Record(SmileOf(7, 0.55, Now) with { Observations = [] });
        comparison.Record(SmileOf(30, 0.50, Now) with { Observations = [] });

        var result = comparison.Compare(Now).ShouldNotBeNull();

        result.SmilesVolatilityError.ShouldBe(0);
        result.ByExpiry.ShouldAllBe(expiry => expiry.SurfaceVolatilityError == 0 && expiry.SmileVolatilityError == 0);
    }
}
