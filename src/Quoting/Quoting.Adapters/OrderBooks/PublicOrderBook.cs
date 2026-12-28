using System.Globalization;
using System.Text.Json;
using Quoting.Entities;

namespace Quoting.Adapters.OrderBooks;

public sealed record PublicOrderBook(string Venue, Func<string, Uri> AddressOf, Func<JsonElement, JsonElement> SidesOf, string QuoteCurrency = VenueOrderBook.Dollar, string BidsName = "bids", string AsksName = "asks")
{
    public static readonly PublicOrderBook Kraken = new(
        "Kraken",
        symbol => new Uri($"https://api.kraken.com/0/public/Depth?pair={(symbol == "BTC" ? "XBT" : symbol)}USD&count=500"),
        answer => answer.GetProperty("result").EnumerateObject().First().Value);

    public static readonly PublicOrderBook Coinbase = new(
        "Coinbase",
        symbol => new Uri($"https://api.exchange.coinbase.com/products/{symbol}-USD/book?level=2"),
        answer => answer);

    public static readonly PublicOrderBook Bitstamp = new(
        "Bitstamp",
        symbol => new Uri($"https://www.bitstamp.net/api/v2/order_book/{symbol.ToLowerInvariant()}usd/"),
        answer => answer);

    public static readonly PublicOrderBook Okx = new(
        "OKX",
        symbol => new Uri($"https://www.okx.com/api/v5/market/books?instId={symbol}-USDT&sz=400"),
        answer => answer.GetProperty("data")[0],
        Tether);

    public static readonly PublicOrderBook Binance = new(
        "Binance",
        symbol => new Uri($"https://api.binance.com/api/v3/depth?symbol={symbol}USDT&limit=1000"),
        answer => answer,
        Tether);

    public static readonly PublicOrderBook Bybit = new(
        "Bybit",
        symbol => new Uri($"https://api.bybit.com/v5/market/orderbook?category=spot&symbol={symbol}USDT&limit=1000"),
        answer => answer.GetProperty("result"),
        Tether,
        "b",
        "a");

    private const string Tether = "USDT";

    public static IReadOnlyList<PublicOrderBook> All => [Kraken, Coinbase, Bitstamp, Okx, Binance, Bybit];

    public VenueOrderBook Read(JsonElement answer, decimal takerFee)
    {
        var sides = SidesOf(answer);
        return new VenueOrderBook(Venue, takerFee, LevelsOf(sides.GetProperty(BidsName)), LevelsOf(sides.GetProperty(AsksName)), QuoteCurrency);
    }

    private static BookLevel[] LevelsOf(JsonElement side) =>
        [.. side.EnumerateArray().Select(level => new BookLevel(AmountOf(level[0]), AmountOf(level[1])))];

    private static decimal AmountOf(JsonElement amount) => decimal.Parse(amount.GetString()!, NumberStyles.Float, CultureInfo.InvariantCulture);
}
