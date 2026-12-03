namespace Quoting.Entities.Tests;

public sealed class PricingEdgeTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 9, 0, 0, TimeSpan.Zero);
    private static readonly QuotedOption ChristmasCall = new(Guid.NewGuid(), "BTC", new DateOnly(2026, 12, 25), 62_000m, QuotedRight.Call);

    private static QuoteStream StreamFor(decimal quantity = 1m) =>
        new(Guid.NewGuid(), "client-1", ChristmasCall, quantity, Now, streamLifetime: TimeSpan.FromMinutes(2), quoteValidity: TimeSpan.FromSeconds(2));

    private static OptionPricingInputs Value(double theoreticalValue, decimal tickSize = 5m, ScreenMarket? screen = null) =>
        new(theoreticalValue, tickSize, screen ?? ScreenMarket.None);

    [Fact]
    public void An_option_worth_nothing_is_still_offered_one_tick()
    {
        var quote = QuoteStream.AutomaticPrices(Value(0), AutomaticPricing.Default, 1m);

        (quote.Bid, quote.Ask).ShouldBe((null, 5m));
    }

    [Fact]
    public void A_bid_of_exactly_one_tick_is_kept()
    {
        var quote = QuoteStream.AutomaticPrices(Value(10), AutomaticPricing.Default, 1m);

        (quote.Bid, quote.Ask).ShouldBe((5m, 15m));
    }

    [Fact]
    public void A_screen_bid_sitting_exactly_on_the_value_is_not_matched()
    {
        var quote = QuoteStream.AutomaticPrices(Value(3_160, 20m, new ScreenMarket(3_160m, 10m, null, 0m)), AutomaticPricing.Default, 1m);

        quote.Bid.ShouldBe(3_140m);
    }

    [Fact]
    public void A_screen_ask_sitting_exactly_on_the_value_is_not_matched()
    {
        var quote = QuoteStream.AutomaticPrices(Value(3_180, 20m, new ScreenMarket(null, 0m, 3_180m, 10m)), AutomaticPricing.Default, 1m);

        quote.Ask.ShouldBe(3_200m);
    }

    [Fact]
    public void A_value_that_cannot_be_quoted_leaves_the_current_quote_in_place()
    {
        var stream = StreamFor();
        var quote = stream.Reprice(Value(3_601.3), Now);

        stream.Reprice(Value(double.NaN), Now.AddSeconds(1.5)).ShouldBeNull();
        stream.Reprice(Value(3_601.3, 0m), Now.AddSeconds(1.6)).ShouldBeNull();

        stream.CurrentQuote.ShouldBe(quote);
    }

    [Fact]
    public void A_quote_can_be_hit_until_the_last_instant_of_its_validity()
    {
        var stream = StreamFor();
        var quote = stream.Reprice(Value(3_601.3), Now)!.Value;

        stream.Accept(quote.Version, ClientSide.Buy, Guid.NewGuid(), quote.ValidUntil).IsAccepted.ShouldBeTrue();
    }

    [Fact]
    public void A_replaced_version_is_bought_when_the_ask_is_unchanged()
    {
        var stream = StreamFor();
        var seen = stream.Reprice(Value(3_601.3), Now)!.Value;
        stream.PriceManually(3_590m, seen.Ask, Now.AddMilliseconds(10));

        stream.Accept(seen.Version, ClientSide.Buy, seen.Ask, Guid.NewGuid(), Now.AddMilliseconds(20)).Trade!.Price.ShouldBe(seen.Ask!.Value);
    }

    [Fact]
    public void A_replaced_version_is_sold_when_the_bid_is_unchanged()
    {
        var stream = StreamFor();
        var seen = stream.Reprice(Value(3_601.3), Now)!.Value;
        stream.PriceManually(seen.Bid, 3_700m, Now.AddMilliseconds(10));

        stream.Accept(seen.Version, ClientSide.Sell, seen.Bid, Guid.NewGuid(), Now.AddMilliseconds(20)).Trade!.Price.ShouldBe(seen.Bid!.Value);
    }

    [Fact]
    public void The_trader_bids_only_and_the_client_can_only_sell()
    {
        var stream = StreamFor();
        stream.Reprice(Value(3_601.3), Now);

        var bidOnly = stream.PriceManually(3_550m, null, Now.AddMilliseconds(10))!.Value;

        (bidOnly.Bid, bidOnly.Ask).ShouldBe((3_550m, null));
        stream.Accept(bidOnly.Version, ClientSide.Sell, Guid.NewGuid(), Now.AddMilliseconds(20)).Trade!.Price.ShouldBe(3_550m);
    }

    [Fact]
    public void A_manual_quote_without_any_price_withdraws_the_quote()
    {
        var stream = StreamFor();
        stream.Reprice(Value(3_601.3), Now);

        stream.PriceManually(null, null, Now.AddMilliseconds(10)).ShouldBeNull();

        stream.CurrentQuote.ShouldBeNull();
        stream.Accept(1, ClientSide.Buy, Guid.NewGuid(), Now.AddMilliseconds(20)).Rejection.ShouldBe(AcceptanceRejection.NotStreaming);
    }

    [Fact]
    public void A_manual_ask_of_zero_is_refused_with_its_reason() =>
        Should.Throw<ArgumentException>(() => StreamFor().PriceManually(null, 0m, Now)).Message.ShouldBe("A manual quote has positive prices and its bid below its ask.");

    [Fact]
    public void Refusals_say_why()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => StreamFor(0m)).Message.ShouldStartWith("A stream is requested for a positive quantity.");
        Should.Throw<ArgumentOutOfRangeException>(() => StreamFor().AdjustAutomaticPricing(new AutomaticPricing(0, 0), Now))
            .Message.ShouldStartWith("The half spread is at least one tick and the skew at most 50 ticks.");
    }
}
