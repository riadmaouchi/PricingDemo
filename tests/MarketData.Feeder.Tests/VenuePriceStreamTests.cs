using System.Text;
using System.Text.Json;
using MarketData.Adapters.Sources;
using MarketData.Adapters.Sources.Venues;

namespace MarketData.Feeder.Tests;

public sealed class VenuePriceStreamTests
{
    private static readonly string[] Followed = ["BTC", "ETH"];

    private static VenueTick? Read(IVenuePriceStream stream, string message) =>
        StreamingVenuePriceSource.ReadTick(stream, Encoding.UTF8.GetBytes(message));

    [Fact]
    public void Binance_aggregated_trades_give_the_trade_price()
    {
        var stream = new BinancePriceStream();

        Read(stream, """{"stream":"btcusdt@aggTrade","data":{"e":"aggTrade","E":1795723397017,"s":"BTCUSDT","p":"60712.09000000","q":"0.01","T":1795723397010}}""")
            .ShouldBe(new VenueTick("BTC", 60_712.09, DateTimeOffset.FromUnixTimeMilliseconds(1795723397010), 0.01));
        Read(stream, """{"stream":"btcusdt@aggTrade","data":{"s":"BTCUSDT","p":"60712.09","T":1795723397010}}""").ShouldBe(new VenueTick("BTC", 60_712.09, DateTimeOffset.FromUnixTimeMilliseconds(1795723397010)));
        Read(stream, """{"stream":"btcusdt@aggTrade","data":{"s":"BTCUSDT","p":"60712.09","q":"0","T":1795723397010}}""")?.TradedQuantity.ShouldBeNull();
        Read(stream, """{"stream":"btcusdt@aggTrade","data":{"s":"BTCUSDT","p":"60712.09","q":"-1","T":1795723397010}}""")?.TradedQuantity.ShouldBeNull();
        stream.WebSocketAddressFor(Followed).ToString().ShouldBe("wss://stream.binance.com:9443/stream?streams=btcusdt@aggTrade/ethusdt@aggTrade");
        stream.SubscriptionsFor(Followed).ShouldBeEmpty();
        stream.KeepAliveMessage.ShouldBeNull();
    }

    [Fact]
    public void Bybit_tickers_give_the_last_price_and_need_an_application_ping()
    {
        var stream = new BybitPriceStream();

        Read(stream, """{"topic":"tickers.ETHUSDT","ts":1795723394887,"type":"snapshot","data":{"symbol":"ETHUSDT","lastPrice":"1703.79","usdIndexPrice":"1701.91"}}""")
            .ShouldBe(new VenueTick("ETH", 1_703.79, DateTimeOffset.FromUnixTimeMilliseconds(1795723394887)));
        Read(stream, """{"success":true,"ret_msg":"subscribe","op":"subscribe"}""").ShouldBeNull();
        stream.KeepAliveMessage.ShouldBe("""{"op":"ping"}""");
    }

    [Fact]
    public void Okx_index_tickers_give_the_index_price_and_pongs_are_ignored()
    {
        var stream = new OkxPriceStream();

        Read(stream, """{"arg":{"channel":"index-tickers","instId":"BTC-USD"},"data":[{"instId":"BTC-USD","idxPx":"60643.2","ts":"1795723395530"}]}""")
            .ShouldBe(new VenueTick("BTC", 60_643.2, DateTimeOffset.FromUnixTimeMilliseconds(1795723395530)));
        Read(stream, """{"arg":{"channel":"index-tickers","instId":"BTC-USD"},"data":[]}""").ShouldBeNull();
        Read(stream, "pong").ShouldBeNull();
        stream.WebSocketAddressFor(Followed).Port.ShouldBe(443);
        stream.KeepAliveMessage.ShouldBe("ping");
    }

    [Fact]
    public void Coinbase_tickers_give_the_last_trade_price()
    {
        var stream = new CoinbasePriceStream();

        Read(stream, """{"type":"ticker","sequence":140353419150,"product_id":"BTC-USD","price":"60635.82","best_bid":"60635.81","last_size":"0.0025","time":"2026-11-26T20:03:15.123456Z"}""")
            .ShouldBe(new VenueTick("BTC", 60_635.82, new DateTimeOffset(2026, 11, 26, 20, 3, 15, TimeSpan.Zero).AddTicks(1_234_560), 0.0025));
        Read(stream, """{"type":"subscriptions","channels":[{"name":"ticker","product_ids":["BTC-USD"]}]}""").ShouldBeNull();
        JsonElement.Parse(stream.SubscriptionsFor(Followed).ShouldHaveSingleItem()).GetProperty("product_ids")[0].GetString().ShouldBe("BTC-USD");
    }

    [Fact]
    public void Kraken_tickers_give_the_last_price_as_a_number()
    {
        var stream = new KrakenPriceStream();

        Read(stream, """{"channel":"ticker","type":"snapshot","data":[{"symbol":"BTC/USD","bid":60640.3,"ask":60640.4,"last":60640.4,"timestamp":"2026-11-26T20:03:15.043641Z"}]}""")
            .ShouldBe(new VenueTick("BTC", 60_640.4, new DateTimeOffset(2026, 11, 26, 20, 3, 15, TimeSpan.Zero).AddTicks(436_410)));
        Read(stream, """{"channel":"status","type":"update","data":[{"version":"2.0.10","system":"online"}]}""").ShouldBeNull();
        Read(stream, """{"channel":"heartbeat"}""").ShouldBeNull();
    }

    [Fact]
    public void Bitstamp_live_trades_give_the_trade_price_of_each_followed_pair()
    {
        var stream = new BitstampPriceStream();

        Read(stream, """{"event":"trade","channel":"live_trades_ethusd","data":{"id":1,"price":1703.5,"amount":0.1,"microtimestamp":"1795723397017123"}}""")
            .ShouldBe(new VenueTick("ETH", 1_703.5, DateTimeOffset.UnixEpoch.AddTicks(17_957_233_970_171_230), 0.1));
        Read(stream, """{"event":"bts:subscription_succeeded","channel":"live_trades_btcusd","data":{}}""").ShouldBeNull();
        stream.SubscriptionsFor(Followed).Count.ShouldBe(2);
    }

    [Fact]
    public void Unreadable_or_unexpected_messages_never_stop_the_stream()
    {
        var stream = new BinancePriceStream();

        Read(stream, "not json").ShouldBeNull();
        Read(stream, """{"stream":"btcusdt@aggTrade","data":{"s":"BTCEUR","p":"1"}}""").ShouldBeNull();
        Read(stream, """{"stream":"btcusdt@aggTrade","data":{"s":"BTCUSDT","p":{"nested":true}}}""").ShouldBeNull();
        Read(stream, """[1,2,3]""").ShouldBeNull();
    }

    [Fact]
    public void A_venue_without_a_usable_timestamp_leaves_the_receipt_time_to_the_source()
    {
        var stream = new CoinbasePriceStream();

        Read(stream, """{"type":"ticker","product_id":"BTC-USD","price":"60635.82","time":"not a time"}""")
            .ShouldBe(new VenueTick("BTC", 60_635.82));
        Read(new BybitPriceStream(), """{"topic":"tickers.BTCUSDT","ts":"x","data":{"symbol":"BTCUSDT","lastPrice":"1"}}""")
            .ShouldBe(new VenueTick("BTC", 1));
    }

    private static IReadOnlyList<VenueTick> Trades(IVenuePriceStream stream, string message)
    {
        var (spot, trades) = StreamingVenuePriceSource.Read(stream, Encoding.UTF8.GetBytes(message));
        spot.ShouldBeNull();
        return trades;
    }

    [Fact]
    public void Bybit_public_trades_give_every_trade_of_the_book_with_its_size_and_no_spot_price()
    {
        Trades(new BybitPriceStream(), """{"topic":"publicTrade.BTCUSDT","ts":1798059892203,"type":"snapshot","data":[{"i":"2290000001317686286","T":1798059892202,"p":"47113","v":"0.000107","S":"Sell","seq":122896680838,"s":"BTCUSDT","BT":false,"RPI":false},{"T":1798059892203,"p":"47114","v":"5","S":"Buy","s":"BTCUSDT","BT":true},{"T":1798059892204,"p":"47115","v":"0","s":"BTCUSDT"},{"T":1798059892205,"p":"47116","v":"2","s":"BTCUSDT"}]}""")
            .ShouldBe([new VenueTick("BTC", 47_113, DateTimeOffset.FromUnixTimeMilliseconds(1798059892202), 0.000107), new VenueTick("BTC", 47_116, DateTimeOffset.FromUnixTimeMilliseconds(1798059892205), 2)]);
    }

    [Fact]
    public void Kraken_trades_give_every_trade_with_its_size_and_no_spot_price()
    {
        var tradedAt = new DateTimeOffset(2026, 12, 23, 21, 4, 53, TimeSpan.Zero).AddTicks(5_191_300);

        Trades(new KrakenPriceStream(), """{"channel":"trade","type":"update","data":[{"symbol":"BTC/USD","side":"sell","price":47063.8,"qty":0.00052500,"ord_type":"limit","trade_id":123170105,"timestamp":"2026-12-23T21:04:53.519130Z"},{"symbol":"ETH/USD","side":"sell","price":1521.5,"qty":0.5,"ord_type":"limit","trade_id":7,"timestamp":"2026-12-23T21:04:53.519130Z"},{"symbol":"BTC/EUR","price":1,"qty":1},{"symbol":"BTC/USD","price":47063.8}]}""")
            .ShouldBe([new VenueTick("BTC", 47_063.8, tradedAt, 0.000525), new VenueTick("ETH", 1_521.5, tradedAt, 0.5)]);
    }

    [Theory]
    [InlineData("""{"channel":"trade","type":"update","data":{}}""")]
    [InlineData("""{"channel":"heartbeat"}""")]
    [InlineData("""{"success":false,"ret_msg":"Invalid symbol :[publicTrade.NOPEUSDT]","op":"subscribe"}""")]
    [InlineData("pong")]
    public void A_message_that_is_no_trade_gives_none(string message)
    {
        Trades(new KrakenPriceStream(), message).ShouldBeEmpty();
        Trades(new BybitPriceStream(), message).ShouldBeEmpty();
    }

    [Fact]
    public void A_ticker_gives_a_spot_price_and_no_trade_of_its_own_list()
    {
        StreamingVenuePriceSource.Read(new KrakenPriceStream(), """{"channel":"ticker","type":"update","data":[{"symbol":"BTC/USD","last":60640.4,"price":1,"qty":1}]}"""u8).ShouldSatisfyAllConditions(
            read => read.Spot?.Price.ShouldBe(60_640.4),
            read => read.Trades.ShouldBeEmpty());
    }

    public static TheoryData<IVenuePriceStream, string[]> SubscriptionMessages => new()
    {
        { new BybitPriceStream(), ["""{"op":"subscribe","args":["tickers.BTCUSDT","publicTrade.BTCUSDT"]}""", """{"op":"subscribe","args":["tickers.ETHUSDT","publicTrade.ETHUSDT"]}"""] },
        { new OkxPriceStream(), ["""{"op":"subscribe","args":[{"channel":"index-tickers","instId":"BTC-USD"},{"channel":"index-tickers","instId":"ETH-USD"}]}"""] },
        { new CoinbasePriceStream(), ["""{"type":"subscribe","product_ids":["BTC-USD","ETH-USD"],"channels":["ticker"]}"""] },
        {
            new KrakenPriceStream(),
            ["""{"method":"subscribe","params":{"channel":"ticker","symbol":["BTC/USD","ETH/USD"]}}""", """{"method":"subscribe","params":{"channel":"trade","snapshot":false,"symbol":["BTC/USD","ETH/USD"]}}"""]
        },
        {
            new BitstampPriceStream(),
            ["""{"event":"bts:subscribe","data":{"channel":"live_trades_btcusd"}}""", """{"event":"bts:subscribe","data":{"channel":"live_trades_ethusd"}}"""]
        },
    };

    [Theory]
    [MemberData(nameof(SubscriptionMessages))]
    public void Each_venue_receives_exactly_the_subscription_message_it_documents(IVenuePriceStream stream, string[] expected) =>
        stream.SubscriptionsFor(Followed).ShouldBe(expected);

    [Fact]
    public void A_json_rpc_request_carries_its_version_id_method_and_parameters_in_that_order() =>
        Encoding.UTF8.GetString(VenueRequestJson.JsonRpcRequest(7, "public/subscribe", writer => writer.StringArray("channels", ["deribit_price_index.btc_usd"])))
            .ShouldBe("""{"jsonrpc":"2.0","id":7,"method":"public/subscribe","params":{"channels":["deribit_price_index.btc_usd"]}}""");

    [Fact]
    public void Kraken_and_coinbase_also_follow_the_stablecoins_they_quote_in_dollars_whenever_they_follow_an_underlying()
    {
        IVenuePriceStream kraken = new KrakenPriceStream();
        IVenuePriceStream coinbase = new CoinbasePriceStream();
        IVenuePriceStream binance = new BinancePriceStream();

        kraken.SymbolsFollowedWith(Followed).ShouldBe(["BTC", "ETH", "USDT", "USDC", "EURC", "EUR"]);
        coinbase.SymbolsFollowedWith(Followed).ShouldBe(["BTC", "ETH", "USDT"]);
        coinbase.SymbolsFollowedWith(["USDT", "BTC"]).ShouldBe(["USDT", "BTC"]);
        binance.SymbolsFollowedWith(Followed).ShouldBe(Followed);
        kraken.SymbolsFollowedWith([]).ShouldBeEmpty();
        kraken.SubscriptionsFor(kraken.SymbolsFollowedWith(Followed)).ShouldAllBe(subscription => subscription.Contains("\"USDT/USD\"", StringComparison.Ordinal));
    }

    [Fact]
    public void A_tether_ticker_reads_as_the_tether_symbol_in_dollars()
    {
        var tick = Read(new KrakenPriceStream(), """{"channel":"ticker","type":"update","data":[{"symbol":"USDT/USD","last":1.0004,"timestamp":"2026-12-19T10:00:00.000000Z"}]}""");

        (tick?.UnderlyingSymbol, tick?.Price).ShouldBe(("USDT", 1.0004));
    }
}
