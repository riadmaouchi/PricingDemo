using MarketData.Contracts;
using MarketData.Entities;
using MarketData.UseCases;
using Messaging;
using Microsoft.Extensions.Logging;

namespace MarketData.Adapters.Publishing;

public sealed partial class MessagingVenueSpotPublisher(IMessagePublisher publisher, MarketDataMetrics metrics, ILogger<MessagingVenueSpotPublisher> logger) : IVenueSpotPublisher
{
    public async ValueTask<bool> PublishAsync(UnderlyingPriceQuote venueQuote, CancellationToken cancellationToken)
    {
        try
        {
            await publisher.PublishAsync(
                MarketDataTopics.VenueSpotTicks,
                $"{venueQuote.UnderlyingSymbol}|{venueQuote.Source}",
                new VenueSpotTick(venueQuote.UnderlyingSymbol, venueQuote.Source, venueQuote.Price, venueQuote.QuotedAt),
                cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            metrics.RecordPublicationDeferred(MarketDataTopics.VenueSpotTicks.Name);
            LogPublicationDeferred(exception, venueQuote.UnderlyingSymbol, venueQuote.Source);
            return false;
        }

        metrics.RecordVenueSpotPublication(venueQuote.UnderlyingSymbol, venueQuote.Source);
        return true;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Broker unavailable: spot of {UnderlyingSymbol} on {Venue} not published, sent again with its next tick")]
    private partial void LogPublicationDeferred(Exception exception, string underlyingSymbol, string venue);
}
