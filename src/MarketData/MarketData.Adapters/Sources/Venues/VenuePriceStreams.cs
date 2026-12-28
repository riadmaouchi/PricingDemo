using System.Text.Json;

namespace MarketData.Adapters.Sources.Venues;

public sealed class BinancePriceStream : IVenuePriceStream
{
    public string VenueName => "binance";

    public string? KeepAliveMessage => null;

    public Uri WebSocketAddressFor(IReadOnlyList<string> underlyingSymbols) =>
        new($"wss://stream.binance.com:9443/stream?streams={string.Join('/', underlyingSymbols.Select(symbol => $"{symbol.ToLowerInvariant()}usdt@aggTrade"))}");

    public IReadOnlyList<string> SubscriptionsFor(IReadOnlyList<string> underlyingSymbols) => [];

    public VenueTick? ReadTick(JsonElement message) =>
        VenueStreamParsing.TryGet(message, "data", out var data)
        && VenueStreamParsing.TryGet(data, "s", out var symbol)
        && VenueStreamParsing.TryGet(data, "p", out var price)
        && VenueStreamParsing.WithoutSuffix(symbol.GetString() ?? "", "USDT") is { } underlying
        && VenueStreamParsing.PriceOf(price) is { } value
            ? new VenueTick(underlying, value, VenueStreamParsing.PropertyTimestamp(data, "T", VenueStreamParsing.UnixMillisecondsOf), VenueStreamParsing.QuantityOf(data, "q"))
            : null;
}

public sealed class BybitPriceStream : IVenuePriceStream
{
    public string VenueName => "bybit";

    public string KeepAliveMessage => """{"op":"ping"}""";

    public Uri WebSocketAddressFor(IReadOnlyList<string> underlyingSymbols) => new("wss://stream.bybit.com/v5/public/spot");

    public IReadOnlyList<string> SubscriptionsFor(IReadOnlyList<string> underlyingSymbols) =>
        [.. underlyingSymbols.Select(symbol => VenueRequestJson.Text(writer =>
        {
            writer.WriteStartObject();
            writer.WriteString("op", "subscribe");
            writer.StringArray("args", [$"tickers.{symbol}USDT", $"publicTrade.{symbol}USDT"]);
            writer.WriteEndObject();
        }))];

    public IReadOnlyList<VenueTick> ReadTrades(JsonElement message) =>
        [
            .. VenueStreamParsing.EntriesOf(message)
                .Where(trade => !VenueStreamParsing.TryGet(trade, "BT", out var isBlockTrade) || isBlockTrade.ValueKind != JsonValueKind.True)
                .Select(trade =>
                    VenueStreamParsing.TryGet(trade, "s", out var symbol)
                    && VenueStreamParsing.TryGet(trade, "p", out var price)
                    && VenueStreamParsing.WithoutSuffix(symbol.GetString() ?? "", "USDT") is { } underlying
                    && VenueStreamParsing.PriceOf(price) is { } value
                    && VenueStreamParsing.QuantityOf(trade, "v") is { } quantity
                        ? new VenueTick(underlying, value, VenueStreamParsing.PropertyTimestamp(trade, "T", VenueStreamParsing.UnixMillisecondsOf), quantity)
                        : (VenueTick?)null)
                .OfType<VenueTick>(),
        ];

    public VenueTick? ReadTick(JsonElement message) =>
        VenueStreamParsing.TryGet(message, "data", out var data)
        && VenueStreamParsing.TryGet(data, "symbol", out var symbol)
        && VenueStreamParsing.TryGet(data, "lastPrice", out var price)
        && VenueStreamParsing.WithoutSuffix(symbol.GetString() ?? "", "USDT") is { } underlying
        && VenueStreamParsing.PriceOf(price) is { } value
            ? new VenueTick(underlying, value, VenueStreamParsing.PropertyTimestamp(message, "ts", VenueStreamParsing.UnixMillisecondsOf))
            : null;
}

public sealed class OkxPriceStream : IVenuePriceStream
{
    public string VenueName => "okx";

    public string KeepAliveMessage => "ping";

    public Uri WebSocketAddressFor(IReadOnlyList<string> underlyingSymbols) => new("wss://ws.okx.com/ws/v5/public");

    public IReadOnlyList<string> SubscriptionsFor(IReadOnlyList<string> underlyingSymbols) =>
        [VenueRequestJson.Text(writer =>
        {
            writer.WriteStartObject();
            writer.WriteString("op", "subscribe");
            writer.WriteStartArray("args");
            foreach (var symbol in underlyingSymbols)
            {
                writer.WriteStartObject();
                writer.WriteString("channel", "index-tickers");
                writer.WriteString("instId", $"{symbol}-USD");
                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        })];

    public VenueTick? ReadTick(JsonElement message)
    {
        if (!VenueStreamParsing.TryGet(message, "data", out var data) || data.ValueKind != JsonValueKind.Array || data.GetArrayLength() == 0)
        {
            return null;
        }

        var ticker = data[0];
        return VenueStreamParsing.TryGet(ticker, "instId", out var instrument)
            && VenueStreamParsing.TryGet(ticker, "idxPx", out var price)
            && VenueStreamParsing.WithoutSuffix(instrument.GetString() ?? "", "-USD") is { } underlying
            && VenueStreamParsing.PriceOf(price) is { } value
                ? new VenueTick(underlying, value, VenueStreamParsing.PropertyTimestamp(ticker, "ts", VenueStreamParsing.UnixMillisecondsOf))
                : null;
    }
}

public sealed class CoinbasePriceStream : IVenuePriceStream
{
    private static readonly string[] TickerChannel = ["ticker"];

    public string VenueName => "coinbase";

    public string? KeepAliveMessage => null;

    public Uri WebSocketAddressFor(IReadOnlyList<string> underlyingSymbols) => new("wss://ws-feed.exchange.coinbase.com");

    public IReadOnlyList<string> StablecoinPegSymbols => [StablecoinPegFeed.Tether];

    public IReadOnlyList<string> SubscriptionsFor(IReadOnlyList<string> underlyingSymbols) =>
        [VenueRequestJson.Text(writer =>
        {
            writer.WriteStartObject();
            writer.WriteString("type", "subscribe");
            writer.StringArray("product_ids", underlyingSymbols.Select(symbol => $"{symbol}-USD"));
            writer.StringArray("channels", TickerChannel);
            writer.WriteEndObject();
        })];

    public VenueTick? ReadTick(JsonElement message) =>
        VenueStreamParsing.TryGet(message, "type", out var type) && type.GetString() == "ticker"
        && VenueStreamParsing.TryGet(message, "product_id", out var product)
        && VenueStreamParsing.TryGet(message, "price", out var price)
        && VenueStreamParsing.WithoutSuffix(product.GetString() ?? "", "-USD") is { } underlying
        && VenueStreamParsing.PriceOf(price) is { } value
            ? new VenueTick(underlying, value, VenueStreamParsing.PropertyTimestamp(message, "time", VenueStreamParsing.IsoTimestampOf), VenueStreamParsing.QuantityOf(message, "last_size"))
            : null;
}

public sealed class KrakenPriceStream : IVenuePriceStream
{
    public string VenueName => "kraken";

    public string? KeepAliveMessage => null;

    public Uri WebSocketAddressFor(IReadOnlyList<string> underlyingSymbols) => new("wss://ws.kraken.com/v2");

    public IReadOnlyList<string> StablecoinPegSymbols => [StablecoinPegFeed.Tether, StablecoinPegFeed.UsdCoin, StablecoinPegFeed.EuroCoin, StablecoinPegFeed.Euro];

    public IReadOnlyList<string> SubscriptionsFor(IReadOnlyList<string> underlyingSymbols) =>
        [VenueRequestJson.Text(writer =>
        {
            writer.WriteStartObject();
            writer.WriteString("method", "subscribe");
            writer.WriteStartObject("params");
            writer.WriteString("channel", "ticker");
            writer.StringArray("symbol", underlyingSymbols.Select(symbol => $"{symbol}/USD"));
            writer.WriteEndObject();
            writer.WriteEndObject();
        }),
        VenueRequestJson.Text(writer =>
        {
            writer.WriteStartObject();
            writer.WriteString("method", "subscribe");
            writer.WriteStartObject("params");
            writer.WriteString("channel", "trade");
            writer.WriteBoolean("snapshot", false);
            writer.StringArray("symbol", underlyingSymbols.Select(symbol => $"{symbol}/USD"));
            writer.WriteEndObject();
            writer.WriteEndObject();
        })];

    public IReadOnlyList<VenueTick> ReadTrades(JsonElement message) =>
        VenueStreamParsing.TryGet(message, "channel", out var channel) && channel.GetString() == "trade"
            ? [
                .. VenueStreamParsing.EntriesOf(message)
                    .Select(trade =>
                        VenueStreamParsing.TryGet(trade, "symbol", out var symbol)
                        && VenueStreamParsing.TryGet(trade, "price", out var price)
                        && VenueStreamParsing.WithoutSuffix(symbol.GetString() ?? "", "/USD") is { } underlying
                        && VenueStreamParsing.PriceOf(price) is { } value
                        && VenueStreamParsing.QuantityOf(trade, "qty") is { } quantity
                            ? new VenueTick(underlying, value, VenueStreamParsing.PropertyTimestamp(trade, "timestamp", VenueStreamParsing.IsoTimestampOf), quantity)
                            : (VenueTick?)null)
                    .OfType<VenueTick>(),
            ]
            : [];

    public VenueTick? ReadTick(JsonElement message)
    {
        if (!VenueStreamParsing.TryGet(message, "channel", out var channel) || channel.GetString() != "ticker"
            || !VenueStreamParsing.TryGet(message, "data", out var data) || data.ValueKind != JsonValueKind.Array || data.GetArrayLength() == 0)
        {
            return null;
        }

        var ticker = data[0];
        return VenueStreamParsing.TryGet(ticker, "symbol", out var symbol)
            && VenueStreamParsing.TryGet(ticker, "last", out var price)
            && VenueStreamParsing.WithoutSuffix(symbol.GetString() ?? "", "/USD") is { } underlying
            && VenueStreamParsing.PriceOf(price) is { } value
                ? new VenueTick(underlying, value, VenueStreamParsing.PropertyTimestamp(ticker, "timestamp", VenueStreamParsing.IsoTimestampOf))
                : null;
    }
}

public sealed class BitstampPriceStream : IVenuePriceStream
{
    private const string TradeChannelPrefix = "live_trades_";

    public string VenueName => "bitstamp";

    public string? KeepAliveMessage => null;

    public Uri WebSocketAddressFor(IReadOnlyList<string> underlyingSymbols) => new("wss://ws.bitstamp.net");

    public IReadOnlyList<string> SubscriptionsFor(IReadOnlyList<string> underlyingSymbols) =>
        [.. underlyingSymbols.Select(symbol => VenueRequestJson.Text(writer =>
        {
            writer.WriteStartObject();
            writer.WriteString("event", "bts:subscribe");
            writer.WriteStartObject("data");
            writer.WriteString("channel", $"{TradeChannelPrefix}{symbol.ToLowerInvariant()}usd");
            writer.WriteEndObject();
            writer.WriteEndObject();
        }))];

    public VenueTick? ReadTick(JsonElement message) =>
        VenueStreamParsing.TryGet(message, "event", out var kind) && kind.GetString() == "trade"
        && VenueStreamParsing.TryGet(message, "channel", out var channel)
        && channel.GetString() is { } channelName && channelName.StartsWith(TradeChannelPrefix, StringComparison.Ordinal)
        && VenueStreamParsing.WithoutSuffix(channelName[TradeChannelPrefix.Length..], "usd") is { } underlying
        && VenueStreamParsing.TryGet(message, "data", out var data)
        && VenueStreamParsing.TryGet(data, "price", out var price)
        && VenueStreamParsing.PriceOf(price) is { } value
            ? new VenueTick(underlying.ToUpperInvariant(), value, VenueStreamParsing.PropertyTimestamp(data, "microtimestamp", VenueStreamParsing.UnixMicrosecondsOf), VenueStreamParsing.QuantityOf(data, "amount"))
            : null;
}
