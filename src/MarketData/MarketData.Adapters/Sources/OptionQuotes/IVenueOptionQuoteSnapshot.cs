using MarketData.Entities;

namespace MarketData.Adapters.Sources.OptionQuotes;

public interface IVenueOptionQuoteSnapshot
{
    string Venue { get; }

    TimeSpan? OwnPollingInterval => null;

    Task<IReadOnlyList<OptionQuoteUpdate>> ReadAsync(HttpClient httpClient, IReadOnlyList<string> underlyingSymbols, DateTimeOffset readAt, CancellationToken cancellationToken);
}
