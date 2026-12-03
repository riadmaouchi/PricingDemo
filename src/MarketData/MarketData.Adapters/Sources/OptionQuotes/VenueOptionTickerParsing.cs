using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Json;
using MarketData.Entities;

namespace MarketData.Adapters.Sources.OptionQuotes;

public readonly record struct VenueOptionTerms(string UnderlyingSymbol, DateOnly ExpiryDate, decimal Strike, QuotedOptionRight Right);

public static class VenueOptionTickerParsing
{
    public static VenueOptionTerms? TermsOf(string underlyingSymbol, string expiry, string expiryFormat, string strike, string right)
    {
        if (!DateOnly.TryParseExact(expiry, expiryFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out var expiryDate)
            || !decimal.TryParse(strike, NumberStyles.Number, CultureInfo.InvariantCulture, out var strikePrice)
            || strikePrice <= 0)
        {
            return null;
        }

        QuotedOptionRight? quotedRight = right switch
        {
            "C" => QuotedOptionRight.Call,
            "P" => QuotedOptionRight.Put,
            _ => null,
        };
        return quotedRight is { } known && underlyingSymbol.Length > 0
            ? new VenueOptionTerms(underlyingSymbol, expiryDate, strikePrice, known)
            : null;
    }

    public static string SubscriptionOf(IEnumerable<IReadOnlyList<(string Name, string Value)>> arguments)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("op", "subscribe");
            writer.WriteStartArray("args");
            foreach (var argument in arguments)
            {
                writer.WriteStartObject();
                foreach (var (name, value) in argument)
                {
                    writer.WriteString(name, value);
                }

                writer.WriteEndObject();
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    public static string SubscriptionOf(IEnumerable<string> topics)
    {
        var buffer = new ArrayBufferWriter<byte>();
        using (var writer = new Utf8JsonWriter(buffer))
        {
            writer.WriteStartObject();
            writer.WriteString("op", "subscribe");
            writer.WriteStartArray("args");
            foreach (var topic in topics)
            {
                writer.WriteStringValue(topic);
            }

            writer.WriteEndArray();
            writer.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    public static decimal? PositiveDecimal(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && DecimalOf(value) is > 0 and var positive ? positive : null;

    public static double? PositiveDouble(JsonElement element, string property) =>
        PositiveDecimal(element, property) is { } positive ? (double)positive : null;

    public static DateTimeOffset? UnixMilliseconds(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && DecimalOf(value) is > 0 and var milliseconds
            ? DateTimeOffset.FromUnixTimeMilliseconds((long)milliseconds)
            : null;

    public static string? Text(JsonElement element, string property) =>
        element.ValueKind == JsonValueKind.Object && element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    public static OptionQuoteUpdate Update(
        string venue,
        string venueSymbol,
        VenueOptionTerms terms,
        decimal? bid,
        decimal? ask,
        decimal? mark,
        double? markImpliedVolatility,
        decimal? bidAmount,
        decimal? askAmount,
        DateTimeOffset quotedAt,
        VenueForward? forward = null) =>
        new(
            terms.UnderlyingSymbol,
            terms.ExpiryDate,
            venue,
            quotedAt,
            new ListedOptionQuote(
                venueSymbol,
                terms.Strike,
                terms.Right,
                bid,
                ask,
                mark,
                markImpliedVolatility,
                bid is not null ? bidAmount : null,
                ask is not null ? askAmount : null,
                quotedAt), forward);

    private static decimal? DecimalOf(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Number when value.TryGetDecimal(out var number) => number,
        JsonValueKind.String when decimal.TryParse(value.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) => parsed,
        _ => null,
    };
}
