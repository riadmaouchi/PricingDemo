using System.Text;
using MarketData.Adapters.Sources.OptionQuotes;
using MarketData.Entities;

namespace MarketData.Feeder.Tests;

public sealed class DeribitOptionTickerSourceTests
{
    private static readonly HashSet<string> Followed = ["BTC", "SOL"];

    private static DeribitNotification? Read(string message) => DeribitOptionTickerSource.ReadNotification(Encoding.UTF8.GetBytes(message), Followed);

    [Fact]
    public void An_inverse_ticker_becomes_a_dollar_quote_timed_by_the_venue()
    {
        var notification = Read("""
            {"jsonrpc":"2.0","method":"subscription","params":{"channel":"ticker.BTC-25DEC26-60000-C.100ms","data":{"timestamp":1795714355817,"instrument_name":"BTC-25DEC26-60000-C","best_bid_price":0.059,"best_ask_price":0.06,"mark_price":0.0596,"mark_iv":48.85,"index_price":60000.0,"best_bid_amount":32.3,"best_ask_amount":23.1,"greeks":{"delta":0.5575}}}}
            """);

        var update = notification.ShouldBeOfType<DeribitNotification.TickerQuoted>().Update;
        update.ExpiryDate.ShouldBe(new DateOnly(2026, 12, 25));
        update.QuotedAt.ShouldBe(DateTimeOffset.FromUnixTimeMilliseconds(1795714355817));
        update.Quote.BidPrice.ShouldBe(3_540m);
        update.Quote.AskPrice.ShouldBe(3_600m);
        update.Quote.MarkImpliedVolatility!.Value.ShouldBe(0.4885, 1e-12);
        update.Quote.BidAmount.ShouldBe(32.3m);
        update.Quote.AskAmount.ShouldBe(23.1m);
    }

    [Fact]
    public void A_linear_ticker_is_already_in_dollars_and_an_empty_side_stays_unquoted()
    {
        var notification = Read("""
            {"jsonrpc":"2.0","method":"subscription","params":{"channel":"ticker.SOL_USDC-25DEC26-150-C.100ms","data":{"timestamp":1795714354677,"instrument_name":"SOL_USDC-25DEC26-150-C","best_bid_price":0.0,"best_ask_price":0.21,"best_bid_amount":0.0,"best_ask_amount":120.0,"mark_price":0.1089,"mark_iv":114.75,"index_price":70.87}}}
            """);

        var quote = notification.ShouldBeOfType<DeribitNotification.TickerQuoted>().Update.Quote;
        quote.BidPrice.ShouldBeNull();
        quote.BidAmount.ShouldBeNull();
        quote.AskPrice.ShouldBe(0.21m);
        quote.AskAmount.ShouldBe(120m);
    }

    [Theory]
    [InlineData("created", true)]
    [InlineData("started", true)]
    [InlineData("settled", false)]
    public void A_newly_listed_option_of_a_followed_underlying_is_subscribed_without_reconnecting(string state, bool subscribed)
    {
        var notification = Read("""
            {"jsonrpc":"2.0","method":"subscription","params":{"channel":"instrument.state.option.any","data":{"timestamp":1795714354677,"state":"STATE","instrument_name":"BTC-25DEC26-250000-C"}}}
            """.Replace("STATE", state, StringComparison.Ordinal));

        (notification is DeribitNotification.OptionListed { InstrumentName: "BTC-25DEC26-250000-C" }).ShouldBe(subscribed);
    }

    [Fact]
    public void A_listing_of_an_underlying_nobody_follows_is_ignored() =>
        Read("""
            {"jsonrpc":"2.0","method":"subscription","params":{"channel":"instrument.state.option.any","data":{"state":"created","instrument_name":"ETH-25DEC26-9000-C"}}}
            """).ShouldBeNull();

    [Fact]
    public void A_heartbeat_test_request_asks_for_an_answer_but_a_plain_heartbeat_does_not()
    {
        Read("""{"params":{"type":"test_request"},"method":"heartbeat","jsonrpc":"2.0"}""").ShouldBeOfType<DeribitNotification.HeartbeatRequested>();
        Read("""{"params":{"type":"heartbeat"},"method":"heartbeat","jsonrpc":"2.0"}""").ShouldBeNull();
    }

    [Fact]
    public void Acknowledgements_and_garbage_are_ignored()
    {
        Read("""{"jsonrpc":"2.0","id":1,"result":["instrument.state.option.any"]}""").ShouldBeNull();
        Read("not json").ShouldBeNull();
    }

    [Fact]
    public void Subscriptions_are_split_into_batches_of_ticker_channels()
    {
        var batches = DeribitOptionTickerSource.SubscriptionBatches(["A", "B", "C"], 2).ToArray();

        batches.ShouldBe([["ticker.A.100ms", "ticker.B.100ms"], ["ticker.C.100ms"]]);
    }

    [Fact]
    public void Tickers_are_spread_over_connections_Deribit_keeps_open()
    {
        var instruments = Enumerable.Range(0, 2_500).Select(index => $"BTC-OPTION-{index}").ToArray();

        var shards = DeribitOptionTickerSource.InstrumentShards(instruments, 1_000).ToArray();

        shards.Select(shard => shard.Length).ShouldBe([1_000, 1_000, 500]);
        shards.SelectMany(shard => shard).ShouldBe(instruments);
        DeribitOptionTickerSource.InstrumentShards(instruments, 0).Count().ShouldBe(2_500);
    }

    [Fact]
    public void A_ticker_carries_the_futures_price_of_its_expiry_and_a_synthetic_one_is_told_apart()
    {
        var futures = Read("""
            {"jsonrpc":"2.0","method":"subscription","params":{"channel":"ticker.BTC-25DEC26-60000-C.100ms","data":{"timestamp":1795714355817,"instrument_name":"BTC-25DEC26-60000-C","best_bid_price":0.059,"best_ask_price":0.06,"mark_price":0.0596,"mark_iv":48.85,"index_price":60000.0,"underlying_price":60300.5,"underlying_index":"BTC-25DEC26"}}}
            """).ShouldBeOfType<DeribitNotification.TickerQuoted>().Update;
        var synthetic = Read("""
            {"jsonrpc":"2.0","method":"subscription","params":{"channel":"ticker.BTC-25DEC26-60000-C.100ms","data":{"timestamp":1795714355817,"instrument_name":"BTC-25DEC26-60000-C","best_bid_price":0.059,"best_ask_price":0.06,"index_price":60000.0,"underlying_price":60010,"underlying_index":"SYN.BTC-25DEC26"}}}
            """).ShouldBeOfType<DeribitNotification.TickerQuoted>().Update;
        var none = Read("""
            {"jsonrpc":"2.0","method":"subscription","params":{"channel":"ticker.BTC-25DEC26-60000-C.100ms","data":{"timestamp":1795714355817,"instrument_name":"BTC-25DEC26-60000-C","best_bid_price":0.059,"best_ask_price":0.06,"index_price":60000.0}}}
            """).ShouldBeOfType<DeribitNotification.TickerQuoted>().Update;

        futures.Forward.ShouldBe(new VenueForward(60_300.5m, 60_000m, IsFuturesPrice: true));
        synthetic.Forward.ShouldBe(new VenueForward(60_010m, 60_000m, IsFuturesPrice: false));
        none.Forward.ShouldBeNull();
        DeribitOptionQuotes.ForwardOf(60_000m, null, 60_000m).ShouldBe(new VenueForward(60_000m, 60_000m, IsFuturesPrice: false));
        DeribitOptionQuotes.ForwardOf(0m, "BTC-25DEC26", 60_000m).ShouldBeNull();
    }
}
