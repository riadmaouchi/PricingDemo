namespace Pricing.Entities.Tests;

public sealed class PremiumTickScheduleTests
{
    private static readonly PremiumTickSchedule DeribitInverse = new(0.0001, [new PremiumTickStep(0.005, 0.0005)], IsQuotedInUnderlying: true);
    private static readonly PremiumTickSchedule DeribitLinear = new(5, [], IsQuotedInUnderlying: false);

    [Fact]
    public void A_cheap_inverse_option_ticks_by_the_small_step_converted_at_the_spot() =>
        DeribitInverse.TickSizeInDollarsAt(premiumInDollars: 120, spot: 60_000).ShouldBe(6, 1e-9);

    [Fact]
    public void An_expensive_inverse_option_ticks_by_the_large_step() =>
        DeribitInverse.TickSizeInDollarsAt(premiumInDollars: 3_600, spot: 60_000).ShouldBe(30, 1e-9);

    [Fact]
    public void A_linear_option_ticks_in_dollars_whatever_the_spot() =>
        DeribitLinear.TickSizeInDollarsAt(premiumInDollars: 3_600, spot: 60_000).ShouldBe(5);

    [Theory]
    [InlineData(0.0, 60_000.0)]
    [InlineData(double.NaN, 60_000.0)]
    [InlineData(120.0, 0.0)]
    public void Without_a_price_or_a_spot_the_tick_is_unknown(double premium, double spot) =>
        double.IsNaN(DeribitInverse.TickSizeInDollarsAt(premium, spot)).ShouldBeTrue();

    [Fact]
    public void A_price_exactly_on_a_step_uses_the_tick_of_that_step() =>
        DeribitInverse.TickSizeInDollarsAt(premiumInDollars: 0.005 * 60_000, spot: 60_000).ShouldBe(30, 1e-9);

    [Fact]
    public void A_linear_schedule_compares_the_dollar_premium_with_its_steps()
    {
        var linear = new PremiumTickSchedule(1, [new PremiumTickStep(1_000, 5)], IsQuotedInUnderlying: false);

        linear.TickSizeInDollarsAt(premiumInDollars: 3_600, spot: 60_000).ShouldBe(5);
        linear.TickSizeInDollarsAt(premiumInDollars: 999, spot: 60_000).ShouldBe(1);
    }
}
