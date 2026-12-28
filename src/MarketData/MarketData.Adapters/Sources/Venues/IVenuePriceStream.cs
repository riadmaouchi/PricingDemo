using System.Text.Json;

namespace MarketData.Adapters.Sources.Venues;

public readonly record struct VenueTick(string UnderlyingSymbol, double Price, DateTimeOffset? QuotedAt = null, double? TradedQuantity = null);

public interface IVenuePriceStream
{
    string VenueName { get; }

    Uri WebSocketAddressFor(IReadOnlyList<string> underlyingSymbols);

    IReadOnlyList<string> SubscriptionsFor(IReadOnlyList<string> underlyingSymbols);

    string? KeepAliveMessage { get; }

    VenueTick? ReadTick(JsonElement message);

    IReadOnlyList<VenueTick> ReadTrades(JsonElement message) => [];

    IReadOnlyList<string> StablecoinPegSymbols => [];

    IReadOnlyList<string> SymbolsFollowedWith(IReadOnlyList<string> underlyingSymbols) =>
        underlyingSymbols.Count == 0 ? underlyingSymbols : [.. underlyingSymbols.Concat(StablecoinPegSymbols).Distinct(StringComparer.Ordinal)];
}

public static class StablecoinPegFeed
{
    public const string Tether = "USDT";
    public const string UsdCoin = "USDC";
    public const string EuroCoin = "EURC";
    public const string Euro = "EUR";
}

public static class VenueStreamParsing
{
    public static double? PriceOf(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Number => element.GetDouble(),
        JsonValueKind.String => JsonPriceParsing.ParseDecimalString(element),
        _ => null,
    };

    public static double? QuantityOf(JsonElement element, string name) =>
        TryGet(element, name, out var value) && PriceOf(value) is { } quantity && double.IsFinite(quantity) && quantity > 0 ? quantity : null;

    public static IEnumerable<JsonElement> EntriesOf(JsonElement message) =>
        TryGet(message, "data", out var data) && data.ValueKind == JsonValueKind.Array ? data.EnumerateArray() : [];

    public static DateTimeOffset? UnixMillisecondsOf(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.Number when element.TryGetInt64(out var milliseconds) => DateTimeOffset.FromUnixTimeMilliseconds(milliseconds),
        JsonValueKind.String when long.TryParse(element.GetString(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var milliseconds) =>
            DateTimeOffset.FromUnixTimeMilliseconds(milliseconds),
        _ => null,
    };

    public static DateTimeOffset? UnixMicrosecondsOf(JsonElement element) =>
        element.ValueKind == JsonValueKind.String
        && long.TryParse(element.GetString(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var microseconds)
            ? DateTimeOffset.UnixEpoch.AddTicks(microseconds * 10)
            : null;

    public static DateTimeOffset? IsoTimestampOf(JsonElement element) =>
        element.ValueKind == JsonValueKind.String
        && DateTimeOffset.TryParse(element.GetString(), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.AssumeUniversal, out var timestamp)
            ? timestamp
            : null;

    public static DateTimeOffset? PropertyTimestamp(JsonElement element, string name, Func<JsonElement, DateTimeOffset?> read) =>
        TryGet(element, name, out var value) ? read(value) : null;

    public static bool TryGet(JsonElement element, string name, out JsonElement value)
    {
        value = default;
        return element.ValueKind == JsonValueKind.Object && element.TryGetProperty(name, out value);
    }

    public static string? WithoutSuffix(string venueSymbol, string suffix) =>
        venueSymbol.EndsWith(suffix, StringComparison.Ordinal) && venueSymbol.Length > suffix.Length ? venueSymbol[..^suffix.Length] : null;
}
