using Pricing.Entities;

namespace Pricing.UseCases.Tests;

public sealed class UnlistedOptionValuationTests
{
    private static readonly VolatilitySurface Surface = new([new SurfaceSlice(0.1, 0.025, -0.2, 0.3), new SurfaceSlice(0.5, 0.15, -0.2, 0.3)], 0.002);

    private static readonly ExpiryForward[] Forwards =
    [
        new(new DateOnly(2027, 1, 29), 0.1, 0.05, 60_300, 2, 2),
        new(new DateOnly(2027, 6, 25), 0.5, 0.07, 62_150, 2, 2),
    ];

    private static UnlistedMarket Market(VolatilitySurface? surface = null, double share = 0.95, ExpiryForward[]? forwards = null, double spot = 60_000) =>
        new(surface ?? Surface, share, forwards ?? Forwards, spot, 0.04, 0.01);

    [Fact]
    public void An_expiry_between_two_listed_ones_is_valued_on_the_surface_at_the_interpolated_futures_carry()
    {
        var (value, refusal) = UnlistedOptionValuation.Of(Market(), 0.3, 62_000, OptionRight.Call);

        refusal.ShouldBeNull();
        var unlisted = value.ShouldNotBeNull();
        unlisted.Carry.ShouldBe(0.06, 1e-12);
        unlisted.CarrySource.ShouldBe(UnlistedCarrySource.Futures);
        unlisted.Forward.ShouldBe(60_000 * Math.Exp(0.06 * 0.3), 1e-6);
        unlisted.Volatility.ShouldBe(Surface.VolatilityAt(62_000, unlisted.Forward, 0.3), 1e-12);
        unlisted.YearsToExpiry.ShouldBe(0.3);
        var expected = BlackScholesModel.Value(new UnderlyingMarket(60_000, unlisted.Volatility, 0.04, 0.04 - 0.06), OptionRight.Call, 62_000, 0.3);
        unlisted.Valuation.ShouldBe(expected);
        unlisted.Valuation.TheoreticalValue.ShouldBeGreaterThan(0);
    }

    [Fact]
    public void Put_and_call_of_an_unlisted_expiry_keep_the_parity_of_its_forward()
    {
        var market = Market();
        var call = UnlistedOptionValuation.Of(market, 0.3, 61_000, OptionRight.Call).Value.ShouldNotBeNull();
        var put = UnlistedOptionValuation.Of(market, 0.3, 61_000, OptionRight.Put).Value.ShouldNotBeNull();

        var discount = Math.Exp(-0.04 * 0.3);
        (call.Valuation.TheoreticalValue - put.Valuation.TheoreticalValue).ShouldBe(discount * (call.Forward - 61_000), 1e-6);
    }

    [Fact]
    public void Without_futures_the_carry_comes_from_the_parameters()
    {
        var unlisted = UnlistedOptionValuation.Of(Market(forwards: []), 0.3, 60_000, OptionRight.Put).Value.ShouldNotBeNull();

        unlisted.Carry.ShouldBe(0.03, 1e-12);
        unlisted.CarrySource.ShouldBe(UnlistedCarrySource.Parameters);
    }

    [Theory]
    [InlineData(0.05, 0.05)]
    [InlineData(0.1, 0.05)]
    [InlineData(0.5, 0.07)]
    [InlineData(0.6, 0.07)]
    [InlineData(0.2, 0.055)]
    public void The_carry_is_flat_beyond_the_quoted_futures_and_linear_between_them(double years, double carry)
    {
        var (found, source) = UnlistedOptionValuation.CarryAt(Market(), years);

        found.ShouldBe(carry, 1e-12);
        source.ShouldBe(UnlistedCarrySource.Futures);
    }

    [Fact]
    public void Futures_without_a_finite_carry_or_a_maturity_are_ignored()
    {
        ExpiryForward[] unusable = [new(new DateOnly(2027, 1, 1), 0.2, double.NaN, double.NaN, 0, 0), new(new DateOnly(2026, 12, 1), 0, 0.5, 1, 1, 1)];

        UnlistedOptionValuation.CarryAt(Market(forwards: unusable), 0.3).ShouldBe((0.03, UnlistedCarrySource.Parameters));
    }

    [Fact]
    public void Expiries_on_the_listed_ones_are_valued_and_beyond_them_refused()
    {
        UnlistedOptionValuation.Of(Market(), 0.1, 60_000, OptionRight.Call).Refusal.ShouldBeNull();
        UnlistedOptionValuation.Of(Market(), 0.5, 60_000, OptionRight.Call).Refusal.ShouldBeNull();
        UnlistedOptionValuation.Of(Market(), 0.099, 60_000, OptionRight.Call).Refusal.ShouldBe(UnlistedValuationRefusal.BeyondTheListedExpiries);
        UnlistedOptionValuation.Of(Market(), 0.501, 60_000, OptionRight.Call).Refusal.ShouldBe(UnlistedValuationRefusal.BeyondTheListedExpiries);
    }

    [Fact]
    public void A_surface_outside_the_spreads_values_nothing()
    {
        UnlistedOptionValuation.Of(Market(share: 0.8), 0.3, 60_000, OptionRight.Call).Refusal.ShouldBeNull();
        UnlistedOptionValuation.Of(Market(share: 0.79), 0.3, 60_000, OptionRight.Call).Refusal.ShouldBe(UnlistedValuationRefusal.SurfaceOutsideTheSpreads);
        UnlistedOptionValuation.Of(Market(share: double.NaN), 0.3, 60_000, OptionRight.Call).Refusal.ShouldBe(UnlistedValuationRefusal.SurfaceOutsideTheSpreads);
    }

    [Fact]
    public void A_typed_volatility_needs_neither_a_surface_nor_a_listed_expiry_around()
    {
        var (value, refusal) = UnlistedOptionValuation.AtVolatility(Market(share: double.NaN) with { Surface = null }, 2, 62_000, OptionRight.Put, 0.7);

        refusal.ShouldBeNull();
        var unlisted = value.ShouldNotBeNull();
        (unlisted.Volatility, unlisted.Carry, unlisted.YearsToExpiry).ShouldBe((0.7, 0.07, 2));
        unlisted.Valuation.ShouldBe(BlackScholesModel.Value(new UnderlyingMarket(60_000, 0.7, 0.04, 0.04 - 0.07), OptionRight.Put, 62_000, 2));
        UnlistedOptionValuation.AtVolatility(Market(), 0.3, 62_000, OptionRight.Put, 0).Value!.Value.Volatility.ShouldBe(DeskVolatilityMarks.LowestDeskVolatility);
    }

    [Fact]
    public void A_typed_volatility_values_nothing_without_a_spot_or_valid_terms()
    {
        UnlistedOptionValuation.AtVolatility(Market(spot: 0), 0.3, 60_000, OptionRight.Call, 0.5).Refusal.ShouldBe(UnlistedValuationRefusal.NoSpot);
        UnlistedOptionValuation.AtVolatility(Market(), 0, 60_000, OptionRight.Call, 0.5).Refusal.ShouldBe(UnlistedValuationRefusal.InvalidTerms);
        UnlistedOptionValuation.AtVolatility(Market(), 0.3, 0, OptionRight.Call, 0.5).Refusal.ShouldBe(UnlistedValuationRefusal.InvalidTerms);
    }

    [Fact]
    public void Missing_market_or_invalid_terms_are_refused_by_name()
    {
        UnlistedOptionValuation.Of(Market() with { Surface = null }, 0.3, 60_000, OptionRight.Call).Refusal.ShouldBe(UnlistedValuationRefusal.NoSurface);
        UnlistedOptionValuation.Of(Market(surface: new VolatilitySurface([], 0)), 0.3, 60_000, OptionRight.Call).Refusal.ShouldBe(UnlistedValuationRefusal.NoSurface);
        UnlistedOptionValuation.Of(Market(spot: 0), 0.3, 60_000, OptionRight.Call).Refusal.ShouldBe(UnlistedValuationRefusal.NoSpot);
        UnlistedOptionValuation.Of(Market(spot: double.PositiveInfinity), 0.3, 60_000, OptionRight.Call).Refusal.ShouldBe(UnlistedValuationRefusal.NoSpot);
        UnlistedOptionValuation.Of(Market(), 0, 60_000, OptionRight.Call).Refusal.ShouldBe(UnlistedValuationRefusal.InvalidTerms);
        UnlistedOptionValuation.Of(Market(), 0.3, 0, OptionRight.Call).Refusal.ShouldBe(UnlistedValuationRefusal.InvalidTerms);
        UnlistedOptionValuation.Of(Market(), 0.3, double.NaN, OptionRight.Call).Refusal.ShouldBe(UnlistedValuationRefusal.InvalidTerms);
        UnlistedOptionValuation.Of(Market(), 0.3, double.PositiveInfinity, OptionRight.Call).Refusal.ShouldBe(UnlistedValuationRefusal.InvalidTerms);
    }
}
