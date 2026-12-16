using System.Text.Json;
using MarketData.Entities;

namespace MarketData.Adapters.Sources.OptionQuotes;

public sealed class OkxOptionTickerStream : IVenueOptionTickerStream
{
    private const string InstrumentField = "instId";
    private const string ChannelField = "channel";

    public const string VenueName = "okx";
    public const int ChannelsPerSubscription = 60;
    public const int TickersPerConnection = 300;
    public static readonly Uri RestAddress = new("https://www.okx.com/");

    public string Venue => VenueName;

    public string KeepAliveMessage => "ping";

    public Uri WebSocketAddressFor(IReadOnlyList<string> underlyingSymbols) => new("wss://ws.okx.com/ws/v5/public");

    public async Task<IReadOnlyList<IVenueOptionTickerSession>> OpenSessionsAsync(HttpClient httpClient, IReadOnlyList<string> underlyingSymbols, CancellationToken cancellationToken)
    {
        var contractSizes = new Dictionary<string, decimal>(StringComparer.Ordinal);
        var families = new List<string>();
        foreach (var underlying in underlyingSymbols)
        {
            var family = FamilyOf(underlying);
            using var response = await httpClient.GetAsync(new Uri(RestAddress, $"api/v5/public/instruments?instType=OPTION&instFamily={family}"), cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                continue;
            }

            using var listing = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);
            families.Add(family);
            foreach (var (symbol, size) in ContractSizesOf(listing.RootElement))
            {
                contractSizes[symbol] = size;
            }
        }

        var followed = underlyingSymbols.ToHashSet(StringComparer.Ordinal);
        return
        [
            .. contractSizes.Keys.Order(StringComparer.Ordinal).Chunk(TickersPerConnection).Select(shard => new Session(
                SubscriptionsFor([.. families.Where(family => shard.Any(symbol => symbol.StartsWith($"{family}-", StringComparison.Ordinal)))], shard),
                contractSizes,
                followed)),
        ];
    }

    public static string FamilyOf(string underlyingSymbol) => $"{underlyingSymbol}-USD";

    public static IReadOnlyDictionary<string, decimal> ContractSizesOf(JsonElement listing)
    {
        var sizes = new Dictionary<string, decimal>(StringComparer.Ordinal);
        if (!listing.TryGetProperty("data", out var instruments) || instruments.ValueKind != JsonValueKind.Array)
        {
            return sizes;
        }

        foreach (var instrument in instruments.EnumerateArray())
        {
            if (VenueOptionTickerParsing.Text(instrument, "state") == "live"
                && VenueOptionTickerParsing.Text(instrument, InstrumentField) is { } symbol
                && VenueOptionTickerParsing.PositiveDecimal(instrument, "ctVal") is { } value)
            {
                sizes[symbol] = value * (VenueOptionTickerParsing.PositiveDecimal(instrument, "ctMult") ?? 1m);
            }
        }

        return sizes;
    }

    public static IReadOnlyList<string> SubscriptionsFor(IReadOnlyList<string> families, IReadOnlyList<string> symbols)
    {
        IEnumerable<IReadOnlyList<(string, string)>> familyChannels =
        [
            .. families.Select(family => (IReadOnlyList<(string, string)>)[(ChannelField, "index-tickers"), (InstrumentField, family)]),
            .. families.Select(family => (IReadOnlyList<(string, string)>)[(ChannelField, "opt-summary"), ("instFamily", family)]),
        ];
        return
        [
            VenueOptionTickerParsing.SubscriptionOf(familyChannels),
            .. symbols.Chunk(ChannelsPerSubscription).Select(chunk =>
                VenueOptionTickerParsing.SubscriptionOf(chunk.Select(symbol => (IReadOnlyList<(string, string)>)[(ChannelField, "tickers"), (InstrumentField, symbol)]))),
        ];
    }

    public static VenueOptionTerms? TermsOf(string venueSymbol) =>
        venueSymbol.Split('-') is [var underlying, "USD", var expiry, var strike, var right]
            ? VenueOptionTickerParsing.TermsOf(underlying, expiry, "yyMMdd", strike, right)
            : null;

    private sealed class Session(IReadOnlyList<string> subscriptions, IReadOnlyDictionary<string, decimal> contractSizes, IReadOnlySet<string> followed) : IVenueOptionTickerSession
    {
        private readonly Dictionary<string, decimal> indexByFamily = [with(StringComparer.Ordinal)];
        private readonly Dictionary<string, double> markVolatilityBySymbol = [with(StringComparer.Ordinal)];
        private readonly Dictionary<string, decimal> forwardBySymbol = [with(StringComparer.Ordinal)];

        public IReadOnlyList<string> Subscriptions => subscriptions;

        public IReadOnlyList<OptionQuoteUpdate> ReadQuotes(JsonElement message, DateTimeOffset receivedAt)
        {
            if (!message.TryGetProperty("arg", out var argument) || !message.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
            {
                return [];
            }

            switch (VenueOptionTickerParsing.Text(argument, ChannelField))
            {
                case "index-tickers":
                    RecordIndices(data);
                    return [];
                case "opt-summary":
                    RecordSummaries(data);
                    return [];
                case "tickers":
                    return [.. data.EnumerateArray().Select(ticker => QuoteOf(ticker, receivedAt)).OfType<OptionQuoteUpdate>()];
                default:
                    return [];
            }
        }

        private void RecordIndices(JsonElement data)
        {
            foreach (var index in data.EnumerateArray())
            {
                if (VenueOptionTickerParsing.Text(index, InstrumentField) is { } family && VenueOptionTickerParsing.PositiveDecimal(index, "idxPx") is { } price)
                {
                    indexByFamily[family] = price;
                }
            }
        }

        private void RecordSummaries(JsonElement data)
        {
            foreach (var summary in data.EnumerateArray())
            {
                if (VenueOptionTickerParsing.Text(summary, InstrumentField) is not { } symbol)
                {
                    continue;
                }

                if (VenueOptionTickerParsing.PositiveDouble(summary, "markVol") is { } volatility)
                {
                    markVolatilityBySymbol[symbol] = volatility;
                }

                if (VenueOptionTickerParsing.PositiveDecimal(summary, "fwdPx") is { } forward)
                {
                    forwardBySymbol[symbol] = forward;
                }
            }
        }

        private OptionQuoteUpdate? QuoteOf(JsonElement ticker, DateTimeOffset receivedAt)
        {
            if (VenueOptionTickerParsing.Text(ticker, InstrumentField) is not { } symbol
                || TermsOf(symbol) is not { } terms
                || !followed.Contains(terms.UnderlyingSymbol)
                || !indexByFamily.TryGetValue(FamilyOf(terms.UnderlyingSymbol), out var dollarsPerCoin))
            {
                return null;
            }

            var contractSize = contractSizes.TryGetValue(symbol, out var size) ? size : 1m;
            return VenueOptionTickerParsing.Update(
                VenueName,
                symbol,
                terms,
                InDollars(VenueOptionTickerParsing.PositiveDecimal(ticker, "bidPx"), dollarsPerCoin),
                InDollars(VenueOptionTickerParsing.PositiveDecimal(ticker, "askPx"), dollarsPerCoin),
                null,
                markVolatilityBySymbol.TryGetValue(symbol, out var volatility) ? volatility : null,
                VenueOptionTickerParsing.PositiveDecimal(ticker, "bidSz") * contractSize,
                VenueOptionTickerParsing.PositiveDecimal(ticker, "askSz") * contractSize,
                VenueOptionTickerParsing.UnixMilliseconds(ticker, "ts") ?? receivedAt,
                VenueForward.Of(forwardBySymbol.TryGetValue(symbol, out var forward) ? forward : null, dollarsPerCoin, isFuturesPrice: true));
        }

        private static decimal? InDollars(decimal? coins, decimal dollarsPerCoin) => coins is { } price ? Math.Round(price * dollarsPerCoin, 8) : null;
    }
}
