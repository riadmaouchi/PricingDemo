using System.Text.Json;
using MarketData.Entities;

namespace MarketData.Adapters.Sources.OptionQuotes;

public static class VenueOptionQuoteSnapshots
{
    public static async Task<JsonDocument?> ReadDocumentAsync(HttpClient httpClient, Uri address, CancellationToken cancellationToken)
    {
        using var response = await httpClient.GetAsync(address, cancellationToken);
        return response.IsSuccessStatusCode
            ? await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken)
            : null;
    }

    public static IEnumerable<JsonElement> ItemsOf(JsonElement element, params string[] path)
    {
        var current = element;
        foreach (var property in path)
        {
            if (current.ValueKind != JsonValueKind.Object || !current.TryGetProperty(property, out current))
            {
                return [];
            }
        }

        return current.ValueKind == JsonValueKind.Array ? current.EnumerateArray().ToArray() : [];
    }
}

public sealed class BinanceOptionQuoteSnapshot : IVenueOptionQuoteSnapshot
{
    public static readonly Uri RestAddress = new("https://eapi.binance.com/");

    public string Venue => BinanceOptionTickerStream.VenueName;

    public async Task<IReadOnlyList<OptionQuoteUpdate>> ReadAsync(HttpClient httpClient, IReadOnlyList<string> underlyingSymbols, DateTimeOffset readAt, CancellationToken cancellationToken)
    {
        using var tickers = await VenueOptionQuoteSnapshots.ReadDocumentAsync(httpClient, new Uri(RestAddress, "eapi/v1/ticker"), cancellationToken);
        using var marks = await VenueOptionQuoteSnapshots.ReadDocumentAsync(httpClient, new Uri(RestAddress, "eapi/v1/mark"), cancellationToken);
        return tickers is null ? [] : QuotesOf(tickers.RootElement, marks?.RootElement, underlyingSymbols.ToHashSet(StringComparer.Ordinal), readAt);
    }

    public static IReadOnlyList<OptionQuoteUpdate> QuotesOf(JsonElement tickers, JsonElement? marks, IReadOnlySet<string> followed, DateTimeOffset readAt)
    {
        var markBySymbol = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        if (marks is { ValueKind: JsonValueKind.Array } markList)
        {
            foreach (var mark in markList.EnumerateArray())
            {
                if (VenueOptionTickerParsing.Text(mark, "symbol") is { } symbol)
                {
                    markBySymbol[symbol] = mark;
                }
            }
        }

        return tickers.ValueKind != JsonValueKind.Array
            ? []
            : [.. tickers.EnumerateArray()
                .Select(ticker => (Ticker: ticker, Symbol: VenueOptionTickerParsing.Text(ticker, "symbol")))
                .Where(entry => entry.Symbol is not null && BinanceOptionTickerStream.TermsOf(entry.Symbol) is { } terms && followed.Contains(terms.UnderlyingSymbol))
                .Select(entry =>
                {
                    var hasMark = markBySymbol.TryGetValue(entry.Symbol!, out var mark);
                    return VenueOptionTickerParsing.Update(
                        BinanceOptionTickerStream.VenueName,
                        entry.Symbol!,
                        BinanceOptionTickerStream.TermsOf(entry.Symbol!)!.Value,
                        VenueOptionTickerParsing.PositiveDecimal(entry.Ticker, "bidPrice"),
                        VenueOptionTickerParsing.PositiveDecimal(entry.Ticker, "askPrice"),
                        hasMark ? VenueOptionTickerParsing.PositiveDecimal(mark, "markPrice") : null,
                        hasMark ? VenueOptionTickerParsing.PositiveDouble(mark, "markIV") : null,
                        null,
                        null,
                        readAt);
                })];
    }
}

public sealed class BybitOptionQuoteSnapshot : IVenueOptionQuoteSnapshot
{
    public string Venue => BybitOptionTickerStream.VenueName;

    public async Task<IReadOnlyList<OptionQuoteUpdate>> ReadAsync(HttpClient httpClient, IReadOnlyList<string> underlyingSymbols, DateTimeOffset readAt, CancellationToken cancellationToken)
    {
        var followed = underlyingSymbols.ToHashSet(StringComparer.Ordinal);
        var quotes = new List<OptionQuoteUpdate>();
        foreach (var underlying in underlyingSymbols)
        {
            using var tickers = await VenueOptionQuoteSnapshots.ReadDocumentAsync(httpClient, new Uri(BybitOptionTickerStream.RestAddress, $"v5/market/tickers?category=option&baseCoin={underlying}"), cancellationToken);
            if (tickers is not null)
            {
                quotes.AddRange(QuotesOf(tickers.RootElement, followed, readAt));
            }
        }

        return quotes;
    }

    public static IReadOnlyList<OptionQuoteUpdate> QuotesOf(JsonElement tickers, IReadOnlySet<string> followed, DateTimeOffset readAt)
    {
        var quotedAt = VenueOptionTickerParsing.UnixMilliseconds(tickers, "time") ?? readAt;
        return
        [
            .. VenueOptionQuoteSnapshots.ItemsOf(tickers, "result", "list")
                .Select(ticker => (Ticker: ticker, Symbol: VenueOptionTickerParsing.Text(ticker, "symbol")))
                .Where(entry => entry.Symbol is not null && BybitOptionTickerStream.TermsOf(entry.Symbol) is { } terms && followed.Contains(terms.UnderlyingSymbol))
                .Select(entry => VenueOptionTickerParsing.Update(
                    BybitOptionTickerStream.VenueName,
                    entry.Symbol!,
                    BybitOptionTickerStream.TermsOf(entry.Symbol!)!.Value,
                    VenueOptionTickerParsing.PositiveDecimal(entry.Ticker, "bid1Price"),
                    VenueOptionTickerParsing.PositiveDecimal(entry.Ticker, "ask1Price"),
                    VenueOptionTickerParsing.PositiveDecimal(entry.Ticker, "markPrice"),
                    VenueOptionTickerParsing.PositiveDouble(entry.Ticker, "markIv"),
                    VenueOptionTickerParsing.PositiveDecimal(entry.Ticker, "bid1Size"),
                    VenueOptionTickerParsing.PositiveDecimal(entry.Ticker, "ask1Size"),
                    quotedAt)),
        ];
    }
}

public sealed class OkxOptionQuoteSnapshot : IVenueOptionQuoteSnapshot
{
    public string Venue => OkxOptionTickerStream.VenueName;

    public async Task<IReadOnlyList<OptionQuoteUpdate>> ReadAsync(HttpClient httpClient, IReadOnlyList<string> underlyingSymbols, DateTimeOffset readAt, CancellationToken cancellationToken)
    {
        var quotes = new List<OptionQuoteUpdate>();
        foreach (var underlying in underlyingSymbols)
        {
            var family = OkxOptionTickerStream.FamilyOf(underlying);
            using var instruments = await VenueOptionQuoteSnapshots.ReadDocumentAsync(httpClient, new Uri(OkxOptionTickerStream.RestAddress, $"api/v5/public/instruments?instType=OPTION&instFamily={family}"), cancellationToken);
            if (instruments is null || OkxOptionTickerStream.ContractSizesOf(instruments.RootElement) is not { Count: > 0 } contractSizes)
            {
                continue;
            }

            using var index = await VenueOptionQuoteSnapshots.ReadDocumentAsync(httpClient, new Uri(OkxOptionTickerStream.RestAddress, $"api/v5/market/index-tickers?instId={family}"), cancellationToken);
            using var summaries = await VenueOptionQuoteSnapshots.ReadDocumentAsync(httpClient, new Uri(OkxOptionTickerStream.RestAddress, $"api/v5/public/opt-summary?instFamily={family}"), cancellationToken);
            using var tickers = await VenueOptionQuoteSnapshots.ReadDocumentAsync(httpClient, new Uri(OkxOptionTickerStream.RestAddress, $"api/v5/market/tickers?instType=OPTION&instFamily={family}"), cancellationToken);
            if (index is not null && tickers is not null)
            {
                quotes.AddRange(QuotesOf(underlying, contractSizes, index.RootElement, summaries?.RootElement, tickers.RootElement, readAt));
            }
        }

        return quotes;
    }

    public static IReadOnlyList<OptionQuoteUpdate> QuotesOf(
        string underlying,
        IReadOnlyDictionary<string, decimal> contractSizes,
        JsonElement index,
        JsonElement? summaries,
        JsonElement tickers,
        DateTimeOffset readAt)
    {
        if (VenueOptionQuoteSnapshots.ItemsOf(index, "data").Select(item => VenueOptionTickerParsing.PositiveDecimal(item, "idxPx")).FirstOrDefault() is not { } dollarsPerCoin)
        {
            return [];
        }

        var markVolatilityBySymbol = (summaries is { } summaryDocument ? VenueOptionQuoteSnapshots.ItemsOf(summaryDocument, "data") : [])
            .Select(summary => (Symbol: VenueOptionTickerParsing.Text(summary, "instId"), Volatility: VenueOptionTickerParsing.PositiveDouble(summary, "markVol")))
            .Where(entry => entry.Symbol is not null && entry.Volatility is not null)
            .ToDictionary(entry => entry.Symbol!, entry => entry.Volatility!.Value, StringComparer.Ordinal);
        return
        [
            .. VenueOptionQuoteSnapshots.ItemsOf(tickers, "data")
                .Select(ticker => (Ticker: ticker, Symbol: VenueOptionTickerParsing.Text(ticker, "instId")))
                .Where(entry => entry.Symbol is not null && OkxOptionTickerStream.TermsOf(entry.Symbol) is { } terms && terms.UnderlyingSymbol == underlying)
                .Select(entry =>
                {
                    var contractSize = contractSizes.TryGetValue(entry.Symbol!, out var size) ? size : 1m;
                    return VenueOptionTickerParsing.Update(
                        OkxOptionTickerStream.VenueName,
                        entry.Symbol!,
                        OkxOptionTickerStream.TermsOf(entry.Symbol!)!.Value,
                        InDollars(VenueOptionTickerParsing.PositiveDecimal(entry.Ticker, "bidPx"), dollarsPerCoin),
                        InDollars(VenueOptionTickerParsing.PositiveDecimal(entry.Ticker, "askPx"), dollarsPerCoin),
                        null,
                        markVolatilityBySymbol.TryGetValue(entry.Symbol!, out var volatility) ? volatility : null,
                        VenueOptionTickerParsing.PositiveDecimal(entry.Ticker, "bidSz") * contractSize,
                        VenueOptionTickerParsing.PositiveDecimal(entry.Ticker, "askSz") * contractSize,
                        VenueOptionTickerParsing.UnixMilliseconds(entry.Ticker, "ts") ?? readAt);
                }),
        ];
    }

    private static decimal? InDollars(decimal? coins, decimal dollarsPerCoin) => coins is { } price ? Math.Round(price * dollarsPerCoin, 8) : null;
}
