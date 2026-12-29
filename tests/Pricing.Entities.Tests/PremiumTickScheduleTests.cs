using FsCheck;
using FsCheck.Xunit;

namespace Pricing.Entities.Tests;

public sealed class PremiumTickScheduleTests
{
    private static readonly PremiumTickSchedule DeribitInverse = new(0.0001, [new PremiumTickStep(0.005, 0.0005)], IsQuotedInUnderlying: true);
    private static readonly PremiumTickSchedule DeribitLinear = new(5, [], IsQuotedInUnderlying: false);

    private static double TickSizeOf(PremiumTickSchedule schedule, double premium, double spot) =>
        schedule.TickSizeInDollarsAt(premium, spot, PremiumTickSchedule.ConversionSpotOf(spot));

    [Fact]
    public void A_cheap_inverse_option_ticks_by_the_small_step_converted_at_the_spot() =>
        TickSizeOf(DeribitInverse, 120, 60_000).ShouldBe(6, 1e-9);

    [Fact]
    public void An_expensive_inverse_option_ticks_by_the_large_step() =>
        TickSizeOf(DeribitInverse, 3_600, 60_000).ShouldBe(30, 1e-9);

    [Fact]
    public void A_linear_option_ticks_in_dollars_whatever_the_spot() =>
        TickSizeOf(DeribitLinear, 3_600, 60_000).ShouldBe(5);

    [Theory]
    [InlineData(0.0, 60_000.0)]
    [InlineData(double.NaN, 60_000.0)]
    [InlineData(120.0, 0.0)]
    public void Without_a_price_or_a_spot_the_tick_is_unknown(double premium, double spot) =>
        double.IsNaN(TickSizeOf(DeribitInverse, premium, spot)).ShouldBeTrue();

    [Fact]
    public void A_price_exactly_on_a_step_uses_the_tick_of_that_step() =>
        TickSizeOf(DeribitInverse, 0.005 * 60_000, 60_000).ShouldBe(30, 1e-9);

    [Fact]
    public void A_linear_schedule_compares_the_dollar_premium_with_its_steps()
    {
        var linear = new PremiumTickSchedule(1, [new PremiumTickStep(1_000, 5)], IsQuotedInUnderlying: false);

        TickSizeOf(linear, 3_600, 60_000).ShouldBe(5);
        TickSizeOf(linear, 999, 60_000).ShouldBe(1);
    }

    [Theory]
    [InlineData(59_750.01)]
    [InlineData(59_999.99)]
    [InlineData(60_249.99)]
    public void The_dollar_tick_of_an_inverse_option_stays_the_same_while_the_spot_barely_moves(double spot) =>
        TickSizeOf(DeribitInverse, 120, spot).ShouldBe(6, 1e-9);

    [Theory]
    [InlineData(60_250.01, 60_500)]
    [InlineData(100_000, 100_000)]
    [InlineData(99_999, 100_000)]
    [InlineData(3_324, 3_300)]
    [InlineData(3_326, 3_350)]
    [InlineData(0.1724, 0.17)]
    public void The_spot_converting_a_tick_moves_by_half_a_unit_of_its_second_digit(double spot, double conversionSpot) =>
        PremiumTickSchedule.ConversionSpotOf(spot).ShouldBe(conversionSpot, 1e-9);

    [Property]
    public bool The_dollar_tick_is_never_more_than_two_and_a_half_percent_from_the_tick_of_the_venue(PositiveInt spotInCents)
    {
        var spot = spotInCents.Get / 100d;
        return Math.Abs((PremiumTickSchedule.ConversionSpotOf(spot) / spot) - 1) <= 0.025 + 1e-9;
    }
}
