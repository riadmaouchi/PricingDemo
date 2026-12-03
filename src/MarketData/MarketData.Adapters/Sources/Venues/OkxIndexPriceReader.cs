namespace MarketData.Adapters.Sources.Venues;

public sealed class OkxIndexPriceReader : IVenuePriceReader
{
    public string VenueName => "okx";

    public Uri BaseAddress { get; } = new("https://www.okx.com/");

    public async Task<double?> ReadLastPriceAsync(HttpClient httpClient, string underlyingSymbol, CancellationToken cancellationToken)
    {
        using var document = await JsonPriceParsing.ReadDocumentAsync(httpClient, $"api/v5/market/index-tickers?instId={underlyingSymbol}-USD", cancellationToken);
        var indexTickers = document.RootElement.GetProperty("data");
        return indexTickers.GetArrayLength() == 0 ? null : JsonPriceParsing.ParseDecimalString(indexTickers[0].GetProperty("idxPx"));
    }
}
