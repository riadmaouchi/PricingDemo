namespace MarketData.Adapters.Sources.Venues;

public interface IVenuePriceReader
{
    string VenueName { get; }

    Uri BaseAddress { get; }

    Task<double?> ReadLastPriceAsync(HttpClient httpClient, string underlyingSymbol, CancellationToken cancellationToken);
}
