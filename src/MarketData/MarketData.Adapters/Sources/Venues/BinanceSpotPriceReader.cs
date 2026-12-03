namespace MarketData.Adapters.Sources.Venues;

public sealed class BinanceSpotPriceReader : IVenuePriceReader
{
    public string VenueName => "binance";

    public Uri BaseAddress { get; } = new("https://api.binance.com/");

    public async Task<double?> ReadLastPriceAsync(HttpClient httpClient, string underlyingSymbol, CancellationToken cancellationToken)
    {
        using var document = await JsonPriceParsing.ReadDocumentAsync(httpClient, $"api/v3/ticker/price?symbol={underlyingSymbol}USDT", cancellationToken);
        return JsonPriceParsing.ParseDecimalString(document.RootElement.GetProperty("price"));
    }
}
