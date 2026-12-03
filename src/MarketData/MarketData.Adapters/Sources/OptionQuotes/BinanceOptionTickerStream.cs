using System.Text.Json;
using MarketData.Entities;

namespace MarketData.Adapters.Sources.OptionQuotes;

public sealed class BinanceOptionTickerStream : IVenueOptionTickerStream
{
    public const string VenueName = "binance";

    public string Venue => VenueName;

    public string? KeepAliveMessage => null;

    public Uri WebSocketAddressFor(IReadOnlyList<string> underlyingSymbols) =>
        new($"wss://fstream.binance.com/market/stream?streams={string.Join('/', underlyingSymbols.Select(symbol => $"{symbol.ToLowerInvariant()}usdt@optionMarkPrice"))}");

    public Task<IReadOnlyList<IVenueOptionTickerSession>> OpenSessionsAsync(HttpClient httpClient, IReadOnlyList<string> underlyingSymbols, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<IVenueOptionTickerSession>>([new Session(underlyingSymbols.ToHashSet(StringComparer.Ordinal))]);

    public static VenueOptionTerms? TermsOf(string venueSymbol) =>
        venueSymbol.Split('-') is [var underlying, var expiry, var strike, var right]
            ? VenueOptionTickerParsing.TermsOf(underlying, expiry, "yyMMdd", strike, right)
            : null;

    private sealed class Session(IReadOnlySet<string> followed) : IVenueOptionTickerSession
    {
        public IReadOnlyList<string> Subscriptions => [];

        public IReadOnlyList<OptionQuoteUpdate> ReadQuotes(JsonElement message, DateTimeOffset receivedAt)
        {
            if (!message.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
            {
                return [];
            }

            var updates = new List<OptionQuoteUpdate>(data.GetArrayLength());
            foreach (var ticker in data.EnumerateArray())
            {
                if (VenueOptionTickerParsing.Text(ticker, "s") is { } symbol && TermsOf(symbol) is { } terms && followed.Contains(terms.UnderlyingSymbol))
                {
                    updates.Add(VenueOptionTickerParsing.Update(
                        VenueName,
                        symbol,
                        terms,
                        VenueOptionTickerParsing.PositiveDecimal(ticker, "bo"),
                        VenueOptionTickerParsing.PositiveDecimal(ticker, "ao"),
                        VenueOptionTickerParsing.PositiveDecimal(ticker, "mp"),
                        VenueOptionTickerParsing.PositiveDouble(ticker, "vo"),
                        VenueOptionTickerParsing.PositiveDecimal(ticker, "bq"),
                        VenueOptionTickerParsing.PositiveDecimal(ticker, "aq"),
                        VenueOptionTickerParsing.UnixMilliseconds(ticker, "E") ?? receivedAt));
                }
            }

            return updates;
        }
    }
}
