using System.Text.Json;
using MarketData.Entities;

namespace MarketData.Adapters.Sources.OptionQuotes;

public interface IVenueOptionTickerStream
{
    string Venue { get; }

    string? KeepAliveMessage { get; }

    Uri WebSocketAddressFor(IReadOnlyList<string> underlyingSymbols);

    Task<IReadOnlyList<IVenueOptionTickerSession>> OpenSessionsAsync(HttpClient httpClient, IReadOnlyList<string> underlyingSymbols, CancellationToken cancellationToken);
}

public interface IVenueOptionTickerSession
{
    IReadOnlyList<string> Subscriptions { get; }

    IReadOnlyList<OptionQuoteUpdate> ReadQuotes(JsonElement message, DateTimeOffset receivedAt);
}
