using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;
using Instruments.Entities;

namespace Instruments.UseCases.Tests;

public sealed class TickSizeScheduleTests
{
    private static readonly TickSizeSchedule DeribitInverseOption = new(0.0001m, [new TickSizeStep(0.005m, 0.0005m)]);

    public static class QuotablePrices
    {
        public static Arbitrary<decimal> Prices() =>
            Gen.Choose(1, 2_000_000).Select(tenThousandths => tenThousandths / 100_000m).ToArbitrary();
    }

    private static decimal Price(string value) => decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture);

    [Theory]
    [InlineData("0.0042", "0.0001")]
    [InlineData("0.005", "0.0005")]
    [InlineData("0.0315", "0.0005")]
    public void Tick_size_follows_the_price_steps(string price, string expectedTickSize) =>
        DeribitInverseOption.TickSizeAt(Price(price)).ShouldBe(Price(expectedTickSize));

    [Theory]
    [InlineData("0.00437", "0.0043", "0.0044")]
    [InlineData("0.0317", "0.0315", "0.032")]
    [InlineData("0.0049", "0.0049", "0.0049")]
    public void Bid_rounds_down_and_ask_rounds_up_to_a_valid_tick(string price, string expectedBid, string expectedAsk)
    {
        DeribitInverseOption.RoundBidDown(Price(price)).ShouldBe(Price(expectedBid));
        DeribitInverseOption.RoundAskUp(Price(price)).ShouldBe(Price(expectedAsk));
    }

    [Fact]
    public void Ask_crossing_into_a_coarser_step_lands_on_the_coarser_tick() =>
        DeribitInverseOption.RoundAskUp(0.00499m).ShouldBe(0.005m);

    [Fact]
    public void Uniform_schedule_uses_one_tick_everywhere()
    {
        var bybitOption = TickSizeSchedule.Uniform(5m);

        bybitOption.RoundBidDown(2_403.7m).ShouldBe(2_400m);
        bybitOption.RoundAskUp(2_403.7m).ShouldBe(2_405m);
        bybitOption.IsOnTick(2_405m).ShouldBeTrue();
        bybitOption.IsOnTick(2_403m).ShouldBeFalse();
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-0.01")]
    public void Non_positive_tick_size_is_rejected(string tickSize) =>
        Should.Throw<ArgumentOutOfRangeException>(() => TickSizeSchedule.Uniform(Price(tickSize)));

    [Fact]
    public void Steps_are_ordered_by_price_whatever_the_venue_order()
    {
        var schedule = new TickSizeSchedule(0.01m, [new TickSizeStep(100m, 1m), new TickSizeStep(10m, 0.1m)]);

        schedule.Steps.Select(step => step.FromPrice).ShouldBe([10m, 100m]);
        schedule.TickSizeAt(50m).ShouldBe(0.1m);
    }

    [Fact]
    public void Schedules_with_the_same_ticks_are_equal() =>
        new TickSizeSchedule(0.0001m, [new TickSizeStep(0.005m, 0.0005m)]).ShouldBe(DeribitInverseOption);

    [Property(Arbitrary = [typeof(QuotablePrices)])]
    public bool Bid_never_exceeds_the_price_and_ask_never_falls_below_it(decimal price) =>
        DeribitInverseOption.RoundBidDown(price) <= price && DeribitInverseOption.RoundAskUp(price) >= price;

    [Property(Arbitrary = [typeof(QuotablePrices)])]
    public bool Rounded_bid_and_ask_are_always_on_a_valid_tick(decimal price) =>
        DeribitInverseOption.IsOnTick(DeribitInverseOption.RoundBidDown(price)) && DeribitInverseOption.IsOnTick(DeribitInverseOption.RoundAskUp(price));

    [Property(Arbitrary = [typeof(QuotablePrices)])]
    public bool Rounding_never_moves_the_price_by_a_full_tick_or_more(decimal price)
    {
        var tickSize = DeribitInverseOption.TickSizeAt(price);
        return price - DeribitInverseOption.RoundBidDown(price) < tickSize
            && DeribitInverseOption.RoundAskUp(price) - price < DeribitInverseOption.TickSizeAt(DeribitInverseOption.RoundAskUp(price));
    }

    [Property(Arbitrary = [typeof(QuotablePrices)])]
    public bool A_price_already_on_tick_is_left_unchanged(decimal price)
    {
        var onTick = DeribitInverseOption.RoundBidDown(price);
        return DeribitInverseOption.RoundBidDown(onTick) == onTick && DeribitInverseOption.RoundAskUp(onTick) == onTick;
    }
}
