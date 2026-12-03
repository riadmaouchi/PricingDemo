using MarketData.Contracts;
using Messaging;
using Pricing.Contracts;

namespace Pricing.Adapters.MessageHandlers;

public sealed class VenueSpotTickHandler(IGrainFactory grainFactory) : IMessageHandler<VenueSpotTick>
{
    public async ValueTask HandleAsync(VenueSpotTick message, CancellationToken cancellationToken) =>
        await grainFactory.GetGrain<IUnderlyingGrain>(message.UnderlyingSymbol).QuoteVenueSpotAsync(message.Venue, message.Price, message.QuotedAt);
}
