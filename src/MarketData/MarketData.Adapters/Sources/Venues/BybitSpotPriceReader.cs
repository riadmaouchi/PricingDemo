namespace MarketData.Adapters.Sources.Venues;

public sealed class BybitSpotPriceReader : IVenuePriceReader
{
    public string VenueName => "bybit";

    public Uri BaseAddress { get; } = new("https://api.bybit.com/");

    public async Task<double?> ReadLastPriceAsync(HttpClient httpClient, string underlyingSymbol, CancellationToken cancellationToken)
    {
        using var document = await JsonPriceParsing.ReadDocumentAsync(httpClient, $"v5/market/tickers?category=spot&symbol={underlyingSymbol}USDT", cancellationToken);
        var tickers = document.RootElement.GetProperty("result").GetProperty("list");
        return tickers.GetArrayLength() == 0 ? null : JsonPriceParsing.ParseDecimalString(tickers[0].GetProperty("lastPrice"));
    }
}
