using MarketData.Entities;

namespace MarketData.Tests;

public sealed class OptionQuoteBookTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 26, 16, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly Christmas = new(2026, 12, 25);

    private static OptionQuoteUpdate Tick(string symbol, decimal strike, QuotedOptionRight right, decimal bid, DateTimeOffset quotedAt) =>
        new("BTC", Christmas, "deribit", quotedAt, new ListedOptionQuote(symbol, strike, right, bid, bid + 50m, null, null));

    [Fact]
    public void A_late_tick_updates_its_quote_without_moving_the_chain_back_in_time()
    {
        var book = new OptionQuoteBook();
        book.Record(Tick("BTC-25DEC26-60000-C", 60_000m, QuotedOptionRight.Call, 2_400m, Now));
        book.Record(Tick("BTC-25DEC26-61000-C", 61_000m, QuotedOptionRight.Call, 2_000m, Now.AddSeconds(-1)));

        var chain = book.TakeChangedChains().ShouldHaveSingleItem();

        chain.QuotedAt.ShouldBe(Now);
        chain.Quotes.Count.ShouldBe(2);
    }

    [Fact]
    public void Quotes_of_a_chain_are_ordered_by_strike_then_right_then_venue_symbol()
    {
        var book = new OptionQuoteBook();
        book.Record(Tick("BTC_USDC-25DEC26-60000-P", 60_000m, QuotedOptionRight.Put, 2_000m, Now));
        book.Record(Tick("BTC-25DEC26-60000-P", 60_000m, QuotedOptionRight.Put, 2_000m, Now));
        book.Record(Tick("BTC-25DEC26-60000-C", 60_000m, QuotedOptionRight.Call, 2_400m, Now));
        book.Record(Tick("BTC-25DEC26-50000-P", 50_000m, QuotedOptionRight.Put, 500m, Now));

        var quotes = book.TakeChangedChains().ShouldHaveSingleItem().Quotes;

        quotes.Select(quote => quote.VenueSymbol).ShouldBe(["BTC-25DEC26-50000-P", "BTC-25DEC26-60000-C", "BTC-25DEC26-60000-P", "BTC_USDC-25DEC26-60000-P"]);
    }

    [Fact]
    public void The_chain_key_names_underlying_expiry_and_venue() =>
        new OptionChainQuotes("BTC", Christmas, "deribit", Now, []).ChainKey.ShouldBe("BTC|2026-12-25|deribit");

    [Fact]
    public void A_quote_stamped_older_than_the_one_kept_for_the_same_option_is_ignored()
    {
        var book = new OptionQuoteBook();
        book.Record(Tick("BTC-25DEC26-60000-C", 60_000m, QuotedOptionRight.Call, 2_400m, Now) with { Quote = new ListedOptionQuote("BTC-25DEC26-60000-C", 60_000m, QuotedOptionRight.Call, 2_400m, 2_450m, null, null, QuotedAt: Now) });
        book.TakeChangedChains();

        book.Record(Tick("BTC-25DEC26-60000-C", 60_000m, QuotedOptionRight.Call, 2_300m, Now) with { Quote = new ListedOptionQuote("BTC-25DEC26-60000-C", 60_000m, QuotedOptionRight.Call, 2_300m, 2_350m, null, null, QuotedAt: Now.AddMilliseconds(-5)) });

        book.TakeChangedChains().ShouldBeEmpty();
    }

    [Fact]
    public void Quotes_without_a_venue_timestamp_still_replace_each_other_when_they_change()
    {
        var book = new OptionQuoteBook();
        book.Record(Tick("BTC-25DEC26-60000-C", 60_000m, QuotedOptionRight.Call, 2_400m, Now));
        book.TakeChangedChains();

        book.Record(Tick("BTC-25DEC26-60000-C", 60_000m, QuotedOptionRight.Call, 2_410m, Now.AddSeconds(1)));

        book.TakeChangedChains().ShouldHaveSingleItem().Quotes[0].BidPrice.ShouldBe(2_410m);
    }

    private static OptionQuoteUpdate StampedTick(string symbol, decimal strike, decimal bid, DateTimeOffset quotedAt) =>
        new("BTC", Christmas, "okx", quotedAt, new ListedOptionQuote(symbol, strike, QuotedOptionRight.Call, bid, bid + 50m, null, 0.5, 1m, 2m, quotedAt));

    [Fact]
    public void A_venue_restamping_an_unchanged_market_publishes_nothing()
    {
        var book = new OptionQuoteBook();
        book.Record(StampedTick("BTC-USD-261225-60000-C", 60_000m, 2_400m, Now));
        book.TakeChangedChains();

        book.Record(StampedTick("BTC-USD-261225-60000-C", 60_000m, 2_400m, Now.AddSeconds(1)));

        book.TakeChangedChains().ShouldBeEmpty();
    }

    [Fact]
    public void The_next_publication_carries_the_latest_stamp_of_a_quote_whose_market_did_not_move()
    {
        var book = new OptionQuoteBook();
        book.Record(StampedTick("BTC-USD-261225-60000-C", 60_000m, 2_400m, Now));
        book.Record(StampedTick("BTC-USD-261225-61000-C", 61_000m, 2_000m, Now));
        book.TakeChangedChains();

        book.Record(StampedTick("BTC-USD-261225-60000-C", 60_000m, 2_400m, Now.AddSeconds(1)));
        book.Record(StampedTick("BTC-USD-261225-61000-C", 61_000m, 2_005m, Now.AddSeconds(2)));

        var chain = book.TakeChangedChains().ShouldHaveSingleItem();
        chain.QuotedAt.ShouldBe(Now.AddSeconds(2));
        chain.Quotes.Select(quote => (quote.BidPrice, quote.QuotedAt)).ShouldBe([(2_400m, Now.AddSeconds(1)), (2_005m, Now.AddSeconds(2))]);
    }

    [Fact]
    public void A_newly_quoted_option_of_a_known_chain_is_published()
    {
        var book = new OptionQuoteBook();
        book.Record(StampedTick("BTC-USD-261225-60000-C", 60_000m, 2_400m, Now));
        book.TakeChangedChains();

        book.Record(StampedTick("BTC-USD-261225-62000-C", 62_000m, 1_600m, Now));

        book.TakeChangedChains().ShouldHaveSingleItem().Quotes.Count.ShouldBe(2);
    }

    [Fact]
    public void A_venue_still_restamping_an_unchanged_market_is_republished_every_liveness_interval_so_pricing_keeps_it()
    {
        var book = new OptionQuoteBook();
        var liveness = TimeSpan.FromSeconds(30);
        book.Record(StampedTick("BTC-USD-261225-60000-C", 60_000m, 2_400m, Now));
        book.TakeChangedChains(Now, liveness).ShouldHaveSingleItem();

        book.Record(StampedTick("BTC-USD-261225-60000-C", 60_000m, 2_400m, Now.AddSeconds(10)));
        book.TakeChangedChains(Now.AddSeconds(10), liveness).ShouldBeEmpty();
        book.Record(StampedTick("BTC-USD-261225-60000-C", 60_000m, 2_400m, Now.AddSeconds(30)));
        var republished = book.TakeChangedChains(Now.AddSeconds(30), liveness).ShouldHaveSingleItem();

        republished.QuotedAt.ShouldBe(Now.AddSeconds(30));
        book.TakeChangedChains(Now.AddSeconds(70), liveness).ShouldBeEmpty();
    }

    [Fact]
    public void A_silent_venue_is_never_republished_so_pricing_lets_its_quotes_age()
    {
        var book = new OptionQuoteBook();
        book.Record(StampedTick("BTC-USD-261225-60000-C", 60_000m, 2_400m, Now));
        book.TakeChangedChains(Now, TimeSpan.FromSeconds(30));

        book.TakeChangedChains(Now.AddMinutes(5), TimeSpan.FromSeconds(30)).ShouldBeEmpty();
    }

    [Fact]
    public void Without_a_liveness_interval_only_moving_markets_are_published()
    {
        var book = new OptionQuoteBook();
        book.Record(StampedTick("BTC-USD-261225-60000-C", 60_000m, 2_400m, Now));
        book.TakeChangedChains();
        book.Record(StampedTick("BTC-USD-261225-60000-C", 60_000m, 2_400m, Now.AddHours(1)));

        book.TakeChangedChains().ShouldBeEmpty();
    }

    [Fact]
    public void The_latest_venue_forward_travels_with_the_chain_without_republishing_it_on_its_own()
    {
        var book = new OptionQuoteBook();
        var quotedAt = new DateTimeOffset(2026, 12, 3, 10, 0, 0, TimeSpan.Zero);
        var quote = new ListedOptionQuote("BTC-25DEC26-60000-C", 60_000m, QuotedOptionRight.Call, 3_540m, 3_600m, null, 0.49, 1m, 1m, quotedAt);
        book.Record(new OptionQuoteUpdate("BTC", new DateOnly(2026, 12, 25), "deribit", quotedAt, quote, new VenueForward(60_300m, 60_000m, true)));

        var first = book.TakeChangedChains().ShouldHaveSingleItem();
        book.Record(new OptionQuoteUpdate("BTC", new DateOnly(2026, 12, 25), "deribit", quotedAt, quote, new VenueForward(60_320m, 60_010m, true)));
        var onlyTheForwardMoved = book.TakeChangedChains();
        book.Record(new OptionQuoteUpdate("BTC", new DateOnly(2026, 12, 25), "deribit", quotedAt.AddSeconds(1), quote with { BidPrice = 3_545m, QuotedAt = quotedAt.AddSeconds(1) }, new VenueForward(0m, 60_010m, true)));
        var next = book.TakeChangedChains().ShouldHaveSingleItem();

        first.Forward.ShouldBe(new VenueForward(60_300m, 60_000m, true));
        onlyTheForwardMoved.ShouldBeEmpty();
        next.Forward.ShouldBe(new VenueForward(60_320m, 60_010m, true));
    }
}
