namespace MarketData.Adapters.Sources.Venues;

public sealed class BitstampSpotPriceReader : IVenuePriceReader
{
    public string VenueName => "bitstamp";

    public Uri BaseAddress { get; } = new("https://www.bitstamp.net/");

    public async Task<double?> ReadLastPriceAsync(HttpClient httpClient, string underlyingSymbol, CancellationToken cancellationToken)
    {
        using var document = await JsonPriceParsing.ReadDocumentAsync(httpClient, $"api/v2/ticker/{underlyingSymbol.ToLowerInvariant()}usd/", cancellationToken);
        return JsonPriceParsing.ParseDecimalString(document.RootElement.GetProperty("last"));
    }
}
