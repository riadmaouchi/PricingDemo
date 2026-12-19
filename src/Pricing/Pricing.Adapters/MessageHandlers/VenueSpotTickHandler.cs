using MarketData.Contracts;
using Messaging;

namespace Pricing.Adapters.MessageHandlers;

public sealed class VenueSpotTickHandler(MarketDataIngestion ingestion) : IMessageHandler<VenueSpotTick>
{
    public ValueTask HandleAsync(VenueSpotTick message, CancellationToken cancellationToken)
    {
        _ = ingestion.SpotTicks.Offer((message.UnderlyingSymbol, message.Venue), message);
        return ValueTask.CompletedTask;
    }
}
