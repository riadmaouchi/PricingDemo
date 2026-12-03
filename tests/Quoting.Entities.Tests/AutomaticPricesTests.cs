using FsCheck;
using FsCheck.Fluent;
using FsCheck.Xunit;

namespace Quoting.Entities.Tests;

public sealed class AutomaticPricesTests
{
    private static OptionPricingInputs Inputs(double theoreticalValue, decimal tickSize, ScreenMarket? screen = null) =>
        new(theoreticalValue, tickSize, screen ?? ScreenMarket.None);

    [Fact]
    public void Quotes_one_tick_each_side_of_the_theoretical_value_rounded_to_the_nearest_tick()
    {
        var quote = QuoteStream.AutomaticPrices(Inputs(3_601.3, 5m), AutomaticPricing.Default, quantity: 1m);

        (quote.Bid, quote.Ask).ShouldBe((3_595m, 3_605m));
        (quote.SizeTicksOnBid, quote.SizeTicksOnAsk).ShouldBe((0, 0));
    }

    [Fact]
    public void A_skew_shifts_both_sides_by_whole_ticks()
    {
        var quote = QuoteStream.AutomaticPrices(Inputs(3_600, 5m), new AutomaticPricing(HalfSpreadInTicks: 1, SkewInTicks: 2), quantity: 1m);

        (quote.Bid, quote.Ask).ShouldBe((3_605m, 3_615m));
    }

    [Fact]
    public void An_option_worth_less_than_the_spread_is_only_offered()
    {
        var quote = QuoteStream.AutomaticPrices(Inputs(0.7, 0.5m), AutomaticPricing.Default, quantity: 1m);

        quote.Bid.ShouldBeNull();
        quote.Ask.ShouldBe(1m);
    }

    [Theory]
    [InlineData(double.NaN, 5.0)]
    [InlineData(-1.0, 5.0)]
    [InlineData(100.0, 0.0)]
    public void Without_a_meaningful_value_or_tick_nothing_is_quoted(double theoreticalValue, double tickSize) =>
        QuoteStream.AutomaticPrices(Inputs(theoreticalValue, (decimal)tickSize), AutomaticPricing.Default, 1m).ShouldBe(AutomaticQuote.Nothing);

    [Fact]
    public void A_quantity_the_screen_covers_is_never_quoted_wider_than_the_screen()
    {
        var screen = new ScreenMarket(Bid: 3_160m, BidAmount: 10m, Ask: 3_200m, AskAmount: 10m);

        var quote = QuoteStream.AutomaticPrices(Inputs(3_168.1, 20m, screen), AutomaticPricing.Default, quantity: 1m);

        (quote.Bid, quote.Ask).ShouldBe((3_160m, 3_180m));
    }

    [Fact]
    public void The_screen_is_never_matched_on_the_wrong_side_of_the_theoretical_value()
    {
        var screenAboveValue = new ScreenMarket(Bid: 3_200m, BidAmount: 10m, Ask: 3_120m, AskAmount: 10m);

        var quote = QuoteStream.AutomaticPrices(Inputs(3_168.1, 20m, screenAboveValue), AutomaticPricing.Default, quantity: 1m);

        (quote.Bid, quote.Ask).ShouldBe((3_140m, 3_180m));
    }

    [Fact]
    public void Each_doubling_of_the_quantity_beyond_the_screen_size_widens_that_side_by_one_tick()
    {
        var screen = new ScreenMarket(Bid: 3_160m, BidAmount: 2m, Ask: 3_200m, AskAmount: 8m);

        var quote = QuoteStream.AutomaticPrices(Inputs(3_601.3, 5m, screen), AutomaticPricing.Default, quantity: 10m);

        (quote.SizeTicksOnBid, quote.SizeTicksOnAsk).ShouldBe((3, 1));
        (quote.Bid, quote.Ask).ShouldBe((3_580m, 3_610m));
    }

    [Theory]
    [InlineData(1.0, 0.0, 0)]
    [InlineData(1.0, 1.0, 0)]
    [InlineData(2.0, 1.0, 1)]
    [InlineData(3.0, 1.0, 2)]
    [InlineData(10.0, 0.0, 4)]
    [InlineData(10.0, 10.0, 0)]
    [InlineData(1000000.0, 1.0, SizeAdjustment.MaximumTicks)]
    public void The_size_adjustment_counts_doublings_beyond_the_screen_size(double quantity, double screenAmount, int ticks) =>
        SizeAdjustment.TicksFor((decimal)quantity, (decimal)screenAmount).ShouldBe(ticks);

    [Property]
    public Property Bid_and_ask_sit_on_the_grid_around_the_value_and_never_cross(PositiveInt cents, PositiveInt ticks, PositiveInt halfSpread, PositiveInt quantity)
    {
        var theoreticalValue = cents.Get / 100.0;
        var tickSize = ticks.Get % 50 / 100m + 0.01m;
        var pricing = new AutomaticPricing(halfSpread.Get % 10 + 1, 0);
        var quote = QuoteStream.AutomaticPrices(Inputs(theoreticalValue, tickSize), pricing, quantity.Get % 100 + 1);
        var value = (decimal)theoreticalValue;
        var onGrid = (quote.Ask!.Value % tickSize == 0) && (quote.Bid is null || quote.Bid.Value % tickSize == 0);
        var around = quote.Ask.Value > value && (quote.Bid is null || quote.Bid.Value < value);
        return (onGrid && around).ToProperty();
    }

    [Property]
    public Property A_larger_quantity_is_never_quoted_tighter(PositiveInt cents, PositiveInt quantity)
    {
        var inputs = Inputs(cents.Get, 1m, new ScreenMarket(null, 3m, null, 3m));
        var smaller = QuoteStream.AutomaticPrices(inputs, AutomaticPricing.Default, quantity.Get);
        var larger = QuoteStream.AutomaticPrices(inputs, AutomaticPricing.Default, quantity.Get * 2m);
        return (larger.Ask >= smaller.Ask && (larger.Bid is null || smaller.Bid is null || larger.Bid <= smaller.Bid)).ToProperty();
    }

    [Fact]
    public void Tick_grid_rounds_bids_down_asks_up_and_centres_to_the_nearest_tick()
    {
        TickGrid.Down(101.9m, 0.5m).ShouldBe(101.5m);
        TickGrid.Up(101.1m, 0.5m).ShouldBe(101.5m);
        TickGrid.Down(101.5m, 0.5m).ShouldBe(101.5m);
        TickGrid.Up(101.5m, 0.5m).ShouldBe(101.5m);
        TickGrid.Nearest(101.2m, 0.5m).ShouldBe(101m);
        TickGrid.Nearest(101.25m, 0.5m).ShouldBe(101.5m);
    }

    [Theory]
    [InlineData(0, 0, false)]
    [InlineData(1, 0, true)]
    [InlineData(1, 50, true)]
    [InlineData(1, -50, true)]
    [InlineData(1, 51, false)]
    public void Automatic_pricing_needs_a_spread_and_a_bounded_skew(int halfSpread, int skew, bool isValid) =>
        new AutomaticPricing(halfSpread, skew).IsValid.ShouldBe(isValid);
}
