using MarketData.Entities;

namespace MarketData.UseCases;

public interface IVenueSpotPublisher
{
    ValueTask<bool> PublishAsync(UnderlyingPriceQuote venueQuote, CancellationToken cancellationToken);
}
