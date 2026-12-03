namespace MarketData.Adapters.Sources.Venues;

public sealed class CoinbaseSpotPriceReader : IVenuePriceReader
{
    public string VenueName => "coinbase";

    public Uri BaseAddress { get; } = new("https://api.exchange.coinbase.com/");

    public async Task<double?> ReadLastPriceAsync(HttpClient httpClient, string underlyingSymbol, CancellationToken cancellationToken)
    {
        using var document = await JsonPriceParsing.ReadDocumentAsync(httpClient, $"products/{underlyingSymbol}-USD/ticker", cancellationToken);
        return JsonPriceParsing.ParseDecimalString(document.RootElement.GetProperty("price"));
    }
}
