namespace Quoting.Entities.Tests;

public sealed class QuoteStreamTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 22, 0, 0, TimeSpan.Zero);
    private static readonly QuotedOption ChristmasCall = new(Guid.NewGuid(), "BTC", new DateOnly(2026, 12, 25), 60_000m, QuotedRight.Call);

    private static OptionPricingInputs Value(double theoreticalValue, decimal tickSize) => new(theoreticalValue, tickSize, ScreenMarket.None);

    private static QuoteStream Stream(decimal quantity = 1m) =>
        new(Guid.NewGuid(), "client-1", ChristmasCall, quantity, Now, streamLifetime: TimeSpan.FromMinutes(2), quoteValidity: TimeSpan.FromSeconds(2));

    [Fact]
    public void A_stream_is_requested_for_a_positive_quantity() =>
        Should.Throw<ArgumentOutOfRangeException>(() => Stream(quantity: 0));

    [Fact]
    public void Each_new_price_is_a_new_executable_version_valid_for_a_short_time()
    {
        var stream = Stream();

        var first = stream.Reprice(Value(3_601.3, 5m), Now).ShouldNotBeNull();
        var second = stream.Reprice(Value(3_621.3, 5m), Now.AddMilliseconds(250)).ShouldNotBeNull();

        first.Version.ShouldBe(1);
        first.ValidUntil.ShouldBe(Now.AddSeconds(2));
        first.Quantity.ShouldBe(1m);
        second.Version.ShouldBe(2);
        (second.Bid, second.Ask).ShouldBe((3_615m, 3_625m));
    }

    [Fact]
    public void A_large_request_is_quoted_wider_and_says_by_how_many_ticks()
    {
        var stream = Stream(quantity: 8m);

        var quote = stream.Reprice(new OptionPricingInputs(3_601.3, 5m, new ScreenMarket(3_590m, 2m, 3_610m, 4m)), Now).ShouldNotBeNull();

        (quote.SizeTicksOnBid, quote.SizeTicksOnAsk).ShouldBe((2, 1));
        (quote.Bid, quote.Ask).ShouldBe((3_585m, 3_610m));
    }

    [Fact]
    public void The_last_prices_shown_are_kept_once_the_client_leaves_without_trading()
    {
        var stream = Stream();
        stream.LastShownPrices.ShouldBeNull();
        stream.Reprice(Value(3_601.3, 5m), Now);
        stream.Reprice(Value(3_621.3, 5m), Now.AddSeconds(1));

        stream.Cancel(Now.AddSeconds(2));

        stream.CurrentQuote.ShouldBeNull();
        stream.LastShownPrices.ShouldBe(new ShownPrices(3_615m, 3_625m, Now.AddSeconds(1)));
    }

    [Fact]
    public void Only_the_side_the_client_saw_is_kept_among_the_last_prices_shown()
    {
        var stream = Stream();
        stream.Reprice(Value(3_601.3, 5m), Now);

        stream.PriceManually(3_500m, null, Now.AddSeconds(1), "trader");

        stream.LastShownPrices.ShouldBe(new ShownPrices(3_500m, null, Now.AddSeconds(1)));
    }

    [Fact]
    public void A_value_without_tick_does_not_requote() =>
        Stream().Reprice(Value(3_601.3, 0m), Now).ShouldBeNull();

    [Fact]
    public void The_same_prices_keep_their_version_and_only_have_their_validity_extended()
    {
        var stream = Stream();
        stream.Reprice(Value(3_601.3, 5m), Now);

        stream.Reprice(Value(3_601.4, 5m), Now.AddMilliseconds(500)).ShouldBeNull();
        var extended = stream.Reprice(Value(3_601.4, 5m), Now.AddSeconds(1)).ShouldNotBeNull();

        extended.Version.ShouldBe(1);
        extended.QuotedAt.ShouldBe(Now);
        extended.ValidUntil.ShouldBe(Now.AddSeconds(3));
        (extended.Bid, extended.Ask).ShouldBe((3_595m, 3_605m));
    }

    [Fact]
    public void The_client_buys_at_the_ask_of_the_current_version()
    {
        var stream = Stream();
        var quote = stream.Reprice(Value(3_601.3, 5m), Now)!.Value;
        var tradeId = Guid.NewGuid();

        var acceptance = stream.Accept(quote.Version, ClientSide.Buy, tradeId, Now.AddSeconds(1));

        acceptance.IsAccepted.ShouldBeTrue();
        acceptance.Trade.ShouldBe(new Trade(tradeId, stream.RequestId, "client-1", ChristmasCall, ClientSide.Buy, 1m, 3_605m, 1, Now.AddSeconds(1), PricedWith: quote.PricedWith));
        stream.Status.ShouldBe(QuoteStreamStatus.Accepted);
        stream.CurrentQuote.ShouldBeNull();
    }

    [Fact]
    public void The_client_sells_at_the_bid()
    {
        var stream = Stream();
        var quote = stream.Reprice(Value(3_601.3, 5m), Now)!.Value;

        stream.Accept(quote.Version, ClientSide.Sell, Guid.NewGuid(), Now).Trade!.Price.ShouldBe(3_595m);
    }

    [Fact]
    public void Accepting_a_version_the_desk_has_replaced_is_refused()
    {
        var stream = Stream();
        stream.Reprice(Value(3_601.3, 5m), Now);
        stream.Reprice(Value(3_651.3, 5m), Now.AddMilliseconds(100));

        stream.Accept(1, ClientSide.Buy, Guid.NewGuid(), Now.AddMilliseconds(150)).Rejection.ShouldBe(AcceptanceRejection.StaleQuote);
        stream.Status.ShouldBe(QuoteStreamStatus.Streaming);
    }

    [Fact]
    public void A_client_hitting_a_replaced_version_is_served_when_the_price_did_not_move_against_them()
    {
        var stream = Stream();
        var seen = stream.Reprice(Value(3_601.3, 5m), Now)!.Value;
        var replaced = stream.Reprice(Value(3_591.3, 5m), Now.AddMilliseconds(100))!.Value;

        var buy = stream.Accept(seen.Version, ClientSide.Buy, seen.Ask, Guid.NewGuid(), Now.AddMilliseconds(150));

        buy.Trade!.Price.ShouldBe(replaced.Ask!.Value);
        buy.Trade.QuoteVersion.ShouldBe(replaced.Version);
        replaced.Ask.Value.ShouldBeLessThan(seen.Ask!.Value);
    }

    [Fact]
    public void A_client_hitting_a_replaced_version_at_the_same_price_is_served()
    {
        var stream = Stream();
        var seen = stream.Reprice(Value(3_601.3, 5m), Now)!.Value;
        stream.Reprice(Value(3_601.3, 5m), Now.AddSeconds(1.5));

        stream.Accept(seen.Version, ClientSide.Sell, seen.Bid, Guid.NewGuid(), Now.AddSeconds(1.6)).Trade!.Price.ShouldBe(seen.Bid!.Value);
    }

    [Theory]
    [InlineData(ClientSide.Buy, 3_611.3)]
    [InlineData(ClientSide.Sell, 3_591.3)]
    public void A_client_hitting_a_replaced_version_is_refused_when_the_price_moved_against_them(ClientSide side, double newValue)
    {
        var stream = Stream();
        var seen = stream.Reprice(Value(3_601.3, 5m), Now)!.Value;
        stream.Reprice(Value(newValue, 5m), Now.AddMilliseconds(100));

        var acceptance = stream.Accept(seen.Version, side, seen.PriceFor(side), Guid.NewGuid(), Now.AddMilliseconds(150));

        acceptance.Rejection.ShouldBe(AcceptanceRejection.StaleQuote);
        stream.Status.ShouldBe(QuoteStreamStatus.Streaming);
    }

    [Fact]
    public void Accepting_after_the_validity_of_the_quote_is_refused()
    {
        var stream = Stream();
        stream.Reprice(Value(3_601.3, 5m), Now);

        stream.Accept(1, ClientSide.Buy, Guid.NewGuid(), Now.AddSeconds(2).AddTicks(1)).Rejection.ShouldBe(AcceptanceRejection.QuoteExpired);
    }

    [Fact]
    public void Selling_an_option_only_offered_is_refused()
    {
        var stream = Stream();
        stream.Reprice(Value(0.7, 0.5m), Now);

        stream.Accept(1, ClientSide.Sell, Guid.NewGuid(), Now).Rejection.ShouldBe(AcceptanceRejection.NoPriceOnThatSide);
    }

    [Fact]
    public void A_stream_never_quoted_cannot_be_accepted() =>
        Stream().Accept(1, ClientSide.Buy, Guid.NewGuid(), Now).Rejection.ShouldBe(AcceptanceRejection.NotStreaming);

    [Fact]
    public void The_trader_takes_over_with_manual_prices_that_survive_new_theoretical_values_between_them()
    {
        var stream = Stream();
        stream.Reprice(Value(3_601.3, 5m), Now);

        var manual = stream.PriceManually(3_580m, 3_640m, Now.AddMilliseconds(100)).ShouldNotBeNull();
        stream.Reprice(Value(3_631.3, 5m), Now.AddSeconds(1.5));

        stream.Mode.ShouldBe(PricingMode.Manual);
        (manual.Bid, manual.Ask).ShouldBe((3_580m, 3_640m));
        (stream.CurrentQuote!.Value.Bid, stream.CurrentQuote!.Value.Ask).ShouldBe((3_580m, 3_640m));
    }

    [Fact]
    public void A_manual_side_the_desk_fair_moves_through_is_withdrawn_and_comes_back_when_the_fair_returns()
    {
        var stream = Stream();
        stream.Reprice(Value(3_601.3, 5m), Now);
        stream.PriceManually(3_580m, 3_640m, Now);

        stream.Reprice(Value(3_801.3, 5m), Now.AddSeconds(1));
        (stream.CurrentQuote!.Value.Bid, stream.CurrentQuote!.Value.Ask).ShouldBe((3_580m, null));

        stream.Reprice(Value(3_501.3, 5m), Now.AddSeconds(2));
        (stream.CurrentQuote!.Value.Bid, stream.CurrentQuote!.Value.Ask).ShouldBe((null, 3_640m));

        stream.Reprice(Value(3_601.3, 5m), Now.AddSeconds(3));
        (stream.CurrentQuote!.Value.Bid, stream.CurrentQuote!.Value.Ask).ShouldBe((3_580m, 3_640m));
    }

    [Theory]
    [InlineData(3_610.0, 3_640.0, "bid")]
    [InlineData(3_580.0, 3_600.0, "ask")]
    public void A_manual_price_crossing_the_desk_fair_is_refused_with_the_fair(double bid, double ask, string side)
    {
        var stream = Stream();
        stream.Reprice(Value(3_601.3, 5m), Now);

        var refusal = Should.Throw<ArgumentException>(() => stream.PriceManually((decimal)bid, (decimal)ask, Now));

        refusal.Message.ShouldBe($"A manual {side} cannot cross the desk fair of 3601.3: a bid is at most the fair, an ask at least the fair.");
        stream.Mode.ShouldBe(PricingMode.Automatic);
    }

    [Fact]
    public void A_manual_price_needs_a_known_desk_fair() =>
        Should.Throw<ArgumentException>(() => Stream().PriceManually(3_580m, 3_640m, Now)).Message.ShouldBe("A manual quote needs the desk fair of the option to be known.");

    [Theory]
    [InlineData(3_640.0, 3_580.0)]
    [InlineData(0.0, 3_580.0)]
    [InlineData(3_580.0, -1.0)]
    public void A_manual_quote_has_positive_prices_and_does_not_cross(double bid, double ask)
    {
        var stream = Stream();
        stream.Reprice(Value(3_601.3, 5m), Now);

        Should.Throw<ArgumentException>(() => stream.PriceManually((decimal)bid, (decimal)ask, Now)).Message.ShouldBe("A manual quote has positive prices and its bid below its ask.");
    }

    [Fact]
    public void A_manual_bid_or_ask_on_the_desk_fair_itself_is_accepted_and_stays_while_the_fair_stays()
    {
        var stream = Stream();
        stream.Reprice(Value(3_600, 5m), Now);

        stream.PriceManually(3_600m, 3_601m, Now).ShouldNotBeNull();
        (stream.CurrentQuote!.Value.Bid, stream.CurrentQuote!.Value.Ask).ShouldBe((3_600m, 3_601m));

        stream.PriceManually(3_599m, 3_600m, Now.AddSeconds(1)).ShouldNotBeNull();
        stream.Reprice(Value(3_600, 5m), Now.AddSeconds(2));
        (stream.CurrentQuote!.Value.Bid, stream.CurrentQuote!.Value.Ask).ShouldBe((3_599m, 3_600m));
    }

    [Fact]
    public void Back_to_automatic_pricing_with_a_wider_spread()
    {
        var stream = Stream();
        stream.Reprice(Value(3_601.3, 5m), Now);
        stream.PriceManually(3_580m, 3_640m, Now);

        var quote = stream.AdjustAutomaticPricing(new AutomaticPricing(4, 0), Now.AddMilliseconds(10)).ShouldNotBeNull();

        stream.Mode.ShouldBe(PricingMode.Automatic);
        (quote.Bid, quote.Ask).ShouldBe((3_580m, 3_620m));
        Should.Throw<ArgumentOutOfRangeException>(() => stream.AdjustAutomaticPricing(new AutomaticPricing(0, 0), Now));
    }

    [Fact]
    public void A_pulled_stream_shows_no_price_and_cannot_be_hit_until_resumed()
    {
        var stream = Stream();
        stream.Reprice(Value(3_601.3, 5m), Now);

        stream.Pull(Now);
        stream.Reprice(Value(3_611.3, 5m), Now.AddMilliseconds(100)).ShouldBeNull();
        var accepted = stream.Accept(1, ClientSide.Buy, Guid.NewGuid(), Now.AddMilliseconds(200));
        var resumed = stream.Resume(Now.AddMilliseconds(300)).ShouldNotBeNull();

        stream.CurrentQuote.ShouldBe(resumed);
        accepted.Rejection.ShouldBe(AcceptanceRejection.NotStreaming);
        resumed.Version.ShouldBe(2);
        (resumed.Bid, resumed.Ask).ShouldBe((3_605m, 3_615m));
    }

    [Fact]
    public void A_stream_expires_at_the_end_of_its_lifetime()
    {
        var stream = Stream();
        stream.Reprice(Value(3_601.3, 5m), Now);

        stream.Reprice(Value(3_601.3, 5m), Now.AddMinutes(2)).ShouldBeNull();

        stream.Status.ShouldBe(QuoteStreamStatus.Expired);
        stream.IsOpen.ShouldBeFalse();
        stream.ExpireIfOver(Now).ShouldBeTrue();
    }

    [Fact]
    public void A_cancelled_stream_stays_cancelled()
    {
        var stream = Stream();
        stream.Reprice(Value(3_601.3, 5m), Now);

        stream.Cancel(Now);
        stream.Resume(Now);
        stream.PriceManually(1m, 2m, Now).ShouldBeNull();

        stream.Status.ShouldBe(QuoteStreamStatus.Cancelled);
        stream.CurrentQuote.ShouldBeNull();
    }

    [Fact]
    public void A_settled_stream_ignores_cancellation_pull_and_resume()
    {
        var stream = Stream();
        stream.Reprice(Value(3_601.3, 5m), Now);
        stream.Accept(1, ClientSide.Buy, Guid.NewGuid(), Now);

        stream.Cancel(Now);
        stream.Pull(Now);

        stream.Resume(Now).ShouldBeNull();
        stream.Status.ShouldBe(QuoteStreamStatus.Accepted);
    }

    [Fact]
    public void A_request_stays_priced_by_the_rules_until_someone_else_touches_its_price()
    {
        var stream = Stream();
        stream.IsPricedOnlyBy("rules").ShouldBeTrue();

        stream.AdjustAutomaticPricing(new AutomaticPricing(3, 0), Now, "rules");
        stream.IsPricedOnlyBy("rules").ShouldBeTrue();

        stream.AdjustAutomaticPricing(new AutomaticPricing(4, 1), Now, "alice");
        stream.IsPricedOnlyBy("rules").ShouldBeFalse();
    }
}
