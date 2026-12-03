namespace Pricing.Entities.Tests;

public sealed class ExpirySliceTests
{
    private static readonly UnderlyingMarket Market = new(Spot: 60_000, Volatility: 0.55, RiskFreeRate: 0.04, DividendYield: 0.01);

    [Fact]
    public void Changing_the_volatility_gives_the_slice_built_with_that_volatility()
    {
        var changed = ExpirySlice.ForTimeToExpiry(Market, 0.5).WithVolatility(0.8);
        var built = ExpirySlice.ForTimeToExpiry(Market with { Volatility = 0.8 }, 0.5);

        changed.Market.ShouldBe(built.Market);
        changed.YearsToExpiry.ShouldBe(built.YearsToExpiry);
        changed.SquareRootOfYears.ShouldBe(built.SquareRootOfYears);
        changed.VolatilityTimesSquareRootOfYears.ShouldBe(built.VolatilityTimesSquareRootOfYears, 1e-15);
        changed.RateDiscountFactor.ShouldBe(built.RateDiscountFactor);
        changed.DividendDiscountFactor.ShouldBe(built.DividendDiscountFactor);
        changed.DriftTimesYears.ShouldBe(built.DriftTimesYears, 1e-15);
        changed.DiscountedSpot.ShouldBe(built.DiscountedSpot);
    }

    [Fact]
    public void The_forward_is_the_discounted_spot_over_the_rate_discount_factor() =>
        ExpirySlice.ForTimeToExpiry(Market, 0.5).Forward.ShouldBe(60_000 * Math.Exp(0.03 * 0.5), 1e-9);

    [Fact]
    public void An_expired_slice_has_the_spot_as_forward() =>
        ExpirySlice.ForTimeToExpiry(Market, -1).Forward.ShouldBe(60_000);
}
