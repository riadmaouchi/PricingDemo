using Quoting.Entities;

namespace Quoting.UseCases;

public interface IRecordedMarket
{
    Task<IReadOnlyList<MarketSample>?> SpotSamplesAsync(string underlyingSymbol, DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken);

    Task<IReadOnlyList<MarketSample>?> TradedSecondsAsync(string underlyingSymbol, DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken);

    Task<VolumeProfile?> VolumeProfileAsync(string underlyingSymbol, DateTimeOffset startsAt, DateTimeOffset endsAt, CancellationToken cancellationToken);
}
