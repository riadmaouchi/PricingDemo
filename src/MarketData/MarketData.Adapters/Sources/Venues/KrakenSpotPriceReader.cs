namespace MarketData.Adapters.Sources.Venues;

public sealed class KrakenSpotPriceReader : IVenuePriceReader
{
    public string VenueName => "kraken";

    public Uri BaseAddress { get; } = new("https://api.kraken.com/");

    public async Task<double?> ReadLastPriceAsync(HttpClient httpClient, string underlyingSymbol, CancellationToken cancellationToken)
    {
        var krakenAsset = underlyingSymbol switch
        {
            "BTC" => "XBT",
            "DOGE" => "XDG",
            _ => underlyingSymbol,
        };
        using var document = await JsonPriceParsing.ReadDocumentAsync(httpClient, $"0/public/Ticker?pair={krakenAsset}USD", cancellationToken);
        if (!document.RootElement.TryGetProperty("result", out _))
        {
            return null;
        }

        foreach (var pair in document.RootElement.GetProperty("result").EnumerateObject())
        {
            return JsonPriceParsing.ParseDecimalString(pair.Value.GetProperty("c")[0]);
        }

        return null;
    }
}
