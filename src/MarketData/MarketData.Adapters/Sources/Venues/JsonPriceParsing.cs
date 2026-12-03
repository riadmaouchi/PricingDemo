using System.Globalization;
using System.Text.Json;

namespace MarketData.Adapters.Sources.Venues;

public static class JsonPriceParsing
{
    public static async Task<JsonDocument> ReadDocumentAsync(HttpClient httpClient, string requestUri, CancellationToken cancellationToken)
    {
        await using var stream = await httpClient.GetStreamAsync(requestUri, cancellationToken);
        return await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
    }

    public static double? ParseDecimalString(JsonElement element) =>
        element.ValueKind == JsonValueKind.String
        && double.TryParse(element.GetString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var price)
            ? price
            : null;
}
