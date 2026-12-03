using System.Text.Json.Serialization;
using MarketData.Entities;

namespace MarketData.Adapters.Sources.OptionQuotes;

public static class DeribitOptionQuotes
{
    public const string Venue = "deribit";
    public static readonly string[] SettlementCurrencies = ["BTC", "ETH", "USDC"];

    public static OptionQuoteUpdate? ToUpdate(
        string instrumentName,
        bool isQuotedInDollars,
        decimal? bidPrice,
        decimal? askPrice,
        decimal? markPrice,
        double? markImpliedVolatilityPercent,
        decimal? indexPrice,
        DateTimeOffset quotedAt,
        IReadOnlySet<string> followedUnderlyings,
        decimal? bidAmount = null,
        decimal? askAmount = null,
        VenueForward? forward = null)
    {
        if (!DeribitOptionInstrument.TryParse(instrumentName, out var instrument) || !followedUnderlyings.Contains(instrument.UnderlyingSymbol))
        {
            return null;
        }

        var dollarsPerQuotedUnit = isQuotedInDollars ? 1m : indexPrice ?? 0m;
        if (dollarsPerQuotedUnit <= 0)
        {
            return null;
        }

        return new OptionQuoteUpdate(
            instrument.UnderlyingSymbol,
            instrument.ExpiryDate,
            Venue,
            quotedAt,
            new ListedOptionQuote(
                instrumentName,
                instrument.Strike,
                instrument.Right,
                InDollars(bidPrice, dollarsPerQuotedUnit),
                InDollars(askPrice, dollarsPerQuotedUnit),
                InDollars(markPrice, dollarsPerQuotedUnit),
                markImpliedVolatilityPercent is > 0 ? markImpliedVolatilityPercent / 100 : null,
                bidPrice is > 0 && bidAmount is > 0 ? bidAmount : null,
                askPrice is > 0 && askAmount is > 0 ? askAmount : null,
                quotedAt),
            forward);
    }

    public const string SyntheticUnderlyingPrefix = "SYN.";

    public static VenueForward? ForwardOf(decimal? underlyingPrice, string? underlyingIndex, decimal? indexPrice) =>
        VenueForward.Of(underlyingPrice, indexPrice, isFuturesPrice: underlyingIndex is { Length: > 0 } index && !index.StartsWith(SyntheticUnderlyingPrefix, StringComparison.Ordinal));

    public static bool IsQuotedInDollars(string instrumentName) => instrumentName.Split('-')[0].Contains('_', StringComparison.Ordinal);

    private static decimal? InDollars(decimal? price, decimal dollarsPerQuotedUnit) =>
        price is > 0 ? Math.Round(price.Value * dollarsPerQuotedUnit, 8) : null;
}

public sealed record DeribitTicker(
    [property: JsonPropertyName("instrument_name")] string InstrumentName,
    [property: JsonPropertyName("timestamp")] long TimestampMilliseconds,
    [property: JsonPropertyName("best_bid_price")] decimal? BestBidPrice,
    [property: JsonPropertyName("best_ask_price")] decimal? BestAskPrice,
    [property: JsonPropertyName("mark_price")] decimal? MarkPrice,
    [property: JsonPropertyName("mark_iv")] double? MarkImpliedVolatility,
    [property: JsonPropertyName("index_price")] decimal? IndexPrice,
    [property: JsonPropertyName("best_bid_amount")] decimal? BestBidAmount = null,
    [property: JsonPropertyName("best_ask_amount")] decimal? BestAskAmount = null,
    [property: JsonPropertyName("underlying_price")] decimal? UnderlyingPrice = null,
    [property: JsonPropertyName("underlying_index")] string? UnderlyingIndex = null);

public sealed record DeribitInstrumentsResponse([property: JsonPropertyName("result")] IReadOnlyList<DeribitInstrumentName>? Result);

public sealed record DeribitInstrumentName([property: JsonPropertyName("instrument_name")] string InstrumentName);
