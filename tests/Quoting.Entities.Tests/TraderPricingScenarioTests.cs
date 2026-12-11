namespace Quoting.Entities.Tests;

public sealed class TraderPricingScenarioTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 9, 0, 0, TimeSpan.Zero);
    private static readonly QuotedOption ChristmasCall = new(Guid.NewGuid(), "BTC", new DateOnly(2026, 12, 25), 62_000m, QuotedRight.Call);
    private static readonly ScreenMarket WideScreen = new(Bid: 3_100m, BidAmount: 10m, Ask: 3_300m, AskAmount: 10m);

    private static OptionPricingInputs ValuedAt(double theoreticalValue) => new(theoreticalValue, 20m, WideScreen);

    private static QuoteStream StreamFor(decimal quantity) =>
        new(Guid.NewGuid(), "client-1", ChristmasCall, quantity, Now, streamLifetime: TimeSpan.FromMinutes(2), quoteValidity: TimeSpan.FromSeconds(2));

    private static (decimal? Bid, decimal? Ask) PricesOf(ExecutableQuote? quote) => (quote!.Value.Bid, quote.Value.Ask);

    [Fact]
    public void The_trader_skews_up_to_buy_less_eagerly_and_sell_dearer()
    {
        var stream = StreamFor(1m);
        stream.Reprice(ValuedAt(3_168.1), Now);

        var skewedUp = stream.AdjustAutomaticPricing(new AutomaticPricing(HalfSpreadInTicks: 1, SkewInTicks: 2), Now.AddMilliseconds(10));

        PricesOf(skewedUp).ShouldBe((3_180m, 3_220m));
        skewedUp!.Value.Version.ShouldBe(2);
    }

    [Fact]
    public void The_trader_skews_down_to_get_rid_of_a_position_but_never_bids_below_the_screen_for_a_covered_size()
    {
        var stream = StreamFor(1m);
        stream.Reprice(ValuedAt(3_168.1), Now);

        var skewedDown = stream.AdjustAutomaticPricing(new AutomaticPricing(HalfSpreadInTicks: 1, SkewInTicks: -3), Now.AddMilliseconds(10));

        PricesOf(skewedDown).ShouldBe((3_100m, 3_120m));
    }

    [Fact]
    public void Skewing_down_without_a_screen_moves_both_sides()
    {
        var stream = StreamFor(1m);
        stream.Reprice(new OptionPricingInputs(3_168.1, 20m, ScreenMarket.None), Now);

        var skewedDown = stream.AdjustAutomaticPricing(new AutomaticPricing(HalfSpreadInTicks: 1, SkewInTicks: -3), Now);

        PricesOf(skewedDown).ShouldBe((3_080m, 3_120m));
    }

    [Fact]
    public void A_skewed_quote_keeps_following_the_theoretical_value()
    {
        var stream = StreamFor(1m);
        stream.Reprice(ValuedAt(3_168.1), Now);
        stream.AdjustAutomaticPricing(new AutomaticPricing(HalfSpreadInTicks: 2, SkewInTicks: 1), Now);

        var afterTheMarketMoved = stream.Reprice(ValuedAt(3_250.0), Now.AddMilliseconds(250));

        PricesOf(afterTheMarketMoved).ShouldBe((3_240m, 3_300m));
    }

    [Fact]
    public void Skew_and_size_add_up_on_a_large_request()
    {
        var stream = StreamFor(40m);
        stream.Reprice(ValuedAt(3_168.1), Now);

        var quote = stream.AdjustAutomaticPricing(new AutomaticPricing(HalfSpreadInTicks: 1, SkewInTicks: 1), Now);

        (quote!.Value.SizeTicksOnBid, quote.Value.SizeTicksOnAsk).ShouldBe((2, 2));
        PricesOf(quote).ShouldBe((3_120m, 3_240m));
    }

    [Fact]
    public void A_wider_half_spread_widens_both_sides_around_the_same_centre()
    {
        var stream = StreamFor(1m);
        stream.Reprice(ValuedAt(3_168.1), Now);

        var widened = stream.AdjustAutomaticPricing(new AutomaticPricing(HalfSpreadInTicks: 3, SkewInTicks: 0), Now);

        PricesOf(widened).ShouldBe((3_100m, 3_220m));
    }

    [Fact]
    public void The_trader_offers_only_and_the_client_cannot_sell()
    {
        var stream = StreamFor(1m);
        stream.Reprice(ValuedAt(3_168.1), Now);

        var offerOnly = stream.PriceManually(bid: null, ask: 3_250m, Now.AddMilliseconds(10));
        var sell = stream.Accept(offerOnly!.Value.Version, ClientSide.Sell, Guid.NewGuid(), Now.AddMilliseconds(20));
        var buy = stream.Accept(offerOnly.Value.Version, ClientSide.Buy, Guid.NewGuid(), Now.AddMilliseconds(30));

        PricesOf(offerOnly).ShouldBe((null, 3_250m));
        sell.Rejection.ShouldBe(AcceptanceRejection.NoPriceOnThatSide);
        buy.Trade!.Price.ShouldBe(3_250m);
    }

    [Fact]
    public void A_manual_quote_is_not_moved_by_new_theoretical_values_nor_by_size()
    {
        var stream = StreamFor(40m);
        stream.Reprice(ValuedAt(3_168.1), Now);
        var manual = stream.PriceManually(3_150m, 3_190m, Now);

        stream.Reprice(ValuedAt(3_181.0), Now.AddSeconds(1.5));

        PricesOf(stream.CurrentQuote).ShouldBe((3_150m, 3_190m));
        (stream.CurrentQuote!.Value.SizeTicksOnBid, stream.CurrentQuote.Value.SizeTicksOnAsk).ShouldBe((0, 0));
        stream.CurrentQuote.Value.Version.ShouldBe(manual!.Value.Version);
    }

    [Fact]
    public void Back_to_automatic_prices_the_latest_theoretical_value_with_the_skew_chosen_before()
    {
        var stream = StreamFor(1m);
        stream.Reprice(ValuedAt(3_168.1), Now);
        stream.AdjustAutomaticPricing(new AutomaticPricing(HalfSpreadInTicks: 1, SkewInTicks: 1), Now);
        stream.PriceManually(3_000m, 3_400m, Now);
        stream.Reprice(ValuedAt(3_250.0), Now.AddMilliseconds(100));

        var automatic = stream.AdjustAutomaticPricing(stream.AutomaticPricing, Now.AddMilliseconds(200));

        stream.Mode.ShouldBe(PricingMode.Automatic);
        PricesOf(automatic).ShouldBe((3_260m, 3_300m));
    }

    [Fact]
    public void A_client_hitting_the_automatic_price_the_trader_just_replaced_by_hand_is_refused()
    {
        var stream = StreamFor(1m);
        var automatic = stream.Reprice(ValuedAt(3_168.1), Now)!.Value;
        stream.PriceManually(3_100m, 3_260m, Now.AddMilliseconds(50));

        var lateHit = stream.Accept(automatic.Version, ClientSide.Buy, Guid.NewGuid(), Now.AddMilliseconds(60));
        var hitOnTheManualPrice = stream.Accept(stream.CurrentQuote!.Value.Version, ClientSide.Buy, Guid.NewGuid(), Now.AddMilliseconds(70));

        lateHit.Rejection.ShouldBe(AcceptanceRejection.StaleQuote);
        hitOnTheManualPrice.Trade!.Price.ShouldBe(3_260m);
    }

    [Fact]
    public void Adjustments_made_while_pulled_are_published_on_resume()
    {
        var stream = StreamFor(1m);
        stream.Reprice(ValuedAt(3_168.1), Now);
        stream.Pull(Now);

        var whilePulled = stream.AdjustAutomaticPricing(new AutomaticPricing(HalfSpreadInTicks: 2, SkewInTicks: -1), Now.AddMilliseconds(10));
        var resumed = stream.Resume(Now.AddMilliseconds(20));

        whilePulled.ShouldBeNull();
        stream.CurrentQuote.ShouldBe(resumed);
        PricesOf(resumed).ShouldBe((3_100m, 3_180m));
    }

    [Fact]
    public void A_skew_beyond_fifty_ticks_or_a_spread_below_one_tick_is_refused_and_the_quote_kept()
    {
        var stream = StreamFor(1m);
        var quote = stream.Reprice(ValuedAt(3_168.1), Now);

        Should.Throw<ArgumentOutOfRangeException>(() => stream.AdjustAutomaticPricing(new AutomaticPricing(1, 51), Now));
        Should.Throw<ArgumentOutOfRangeException>(() => stream.AdjustAutomaticPricing(new AutomaticPricing(0, 0), Now));

        stream.CurrentQuote.ShouldBe(quote);
        stream.AutomaticPricing.ShouldBe(AutomaticPricing.Default);
    }
}
