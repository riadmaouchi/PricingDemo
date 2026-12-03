using System.Text.Json;
using MarketData.Entities;

namespace MarketData.Adapters.Sources.OptionQuotes;

public sealed class BybitOptionTickerStream : IVenueOptionTickerStream
{
    public const string VenueName = "bybit";
    public const int TopicsPerSubscription = 50;
    public static readonly Uri RestAddress = new("https://api.bybit.com/");

    public string Venue => VenueName;

    public string KeepAliveMessage => """{"op":"ping"}""";

    public Uri WebSocketAddressFor(IReadOnlyList<string> underlyingSymbols) => new("wss://stream.bybit.com/v5/public/option");

    public async Task<IReadOnlyList<IVenueOptionTickerSession>> OpenSessionsAsync(HttpClient httpClient, IReadOnlyList<string> underlyingSymbols, CancellationToken cancellationToken)
    {
        var symbols = new List<string>();
        foreach (var underlying in underlyingSymbols)
        {
            using var response = await httpClient.GetAsync(new Uri(RestAddress, $"v5/market/instruments-info?category=option&baseCoin={underlying}&limit=1000"), cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                continue;
            }

            using var listing = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
            symbols.AddRange(TradedSymbolsOf(listing.RootElement));
        }

        return [new Session(SubscriptionsFor(symbols), underlyingSymbols.ToHashSet(StringComparer.Ordinal))];
    }

    public static IReadOnlyList<string> TradedSymbolsOf(JsonElement listing) =>
        listing.TryGetProperty("result", out var result) && result.TryGetProperty("list", out var instruments) && instruments.ValueKind == JsonValueKind.Array
            ? [.. instruments.EnumerateArray()
                .Where(instrument => VenueOptionTickerParsing.Text(instrument, "status") == "Trading")
                .Select(instrument => VenueOptionTickerParsing.Text(instrument, "symbol"))
                .OfType<string>()]
            : [];

    public static IReadOnlyList<string> SubscriptionsFor(IReadOnlyList<string> symbols) =>
        [.. symbols.Chunk(TopicsPerSubscription).Select(chunk => VenueOptionTickerParsing.SubscriptionOf(chunk.Select(symbol => $"tickers.{symbol}")))];

    public static VenueOptionTerms? TermsOf(string venueSymbol) =>
        venueSymbol.Split('-') switch
        {
            [var underlying, var expiry, var strike, var right] => VenueOptionTickerParsing.TermsOf(underlying, expiry, "dMMMyy", strike, right),
            [var underlying, var expiry, var strike, var right, _] => VenueOptionTickerParsing.TermsOf(underlying, expiry, "dMMMyy", strike, right),
            _ => null,
        };

    private sealed class Session(IReadOnlyList<string> subscriptions, IReadOnlySet<string> followed) : IVenueOptionTickerSession
    {
        public IReadOnlyList<string> Subscriptions => subscriptions;

        public IReadOnlyList<OptionQuoteUpdate> ReadQuotes(JsonElement message, DateTimeOffset receivedAt)
        {
            if (!message.TryGetProperty("data", out var ticker) || ticker.ValueKind != JsonValueKind.Object
                || VenueOptionTickerParsing.Text(ticker, "symbol") is not { } symbol
                || TermsOf(symbol) is not { } terms
                || !followed.Contains(terms.UnderlyingSymbol))
            {
                return [];
            }

            return
            [
                VenueOptionTickerParsing.Update(
                    VenueName,
                    symbol,
                    terms,
                    VenueOptionTickerParsing.PositiveDecimal(ticker, "bidPrice"),
                    VenueOptionTickerParsing.PositiveDecimal(ticker, "askPrice"),
                    VenueOptionTickerParsing.PositiveDecimal(ticker, "markPrice"),
                    VenueOptionTickerParsing.PositiveDouble(ticker, "markPriceIv"),
                    VenueOptionTickerParsing.PositiveDecimal(ticker, "bidSize"),
                    VenueOptionTickerParsing.PositiveDecimal(ticker, "askSize"),
                    VenueOptionTickerParsing.UnixMilliseconds(message, "ts") ?? receivedAt,
                    VenueForward.Of(
                        VenueOptionTickerParsing.PositiveDecimal(ticker, "underlyingPrice"),
                        VenueOptionTickerParsing.PositiveDecimal(ticker, "indexPrice"),
                        isFuturesPrice: true)),
            ];
        }
    }
}
