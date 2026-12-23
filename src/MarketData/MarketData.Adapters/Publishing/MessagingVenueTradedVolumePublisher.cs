using MarketData.Contracts;
using MarketData.Entities;
using MarketData.UseCases;
using Messaging;
using Microsoft.Extensions.Logging;

namespace MarketData.Adapters.Publishing;

public sealed partial class MessagingVenueTradedVolumePublisher(IMessagePublisher publisher, MarketDataMetrics metrics, ILogger<MessagingVenueTradedVolumePublisher> logger) : IVenueTradedVolumePublisher
{
    public async ValueTask<bool> PublishAsync(TradedSecond tradedSecond, CancellationToken cancellationToken)
    {
        try
        {
            await publisher.PublishAsync(
                MarketDataTopics.VenueTradedVolume,
                $"{tradedSecond.UnderlyingSymbol}|{tradedSecond.Venue}",
                new VenueTradedSecond(
                    tradedSecond.UnderlyingSymbol,
                    tradedSecond.Venue,
                    tradedSecond.StartsAt,
                    tradedSecond.Volume,
                    tradedSecond.Low,
                    tradedSecond.High,
                    tradedSecond.VolumeWeightedPrice,
                    tradedSecond.TradeCount),
                cancellationToken);
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            metrics.RecordPublicationDeferred(MarketDataTopics.VenueTradedVolume.Name);
            LogPublicationDeferred(exception, tradedSecond.UnderlyingSymbol, tradedSecond.Venue);
            return false;
        }

        return true;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Broker unavailable: traded volume of {UnderlyingSymbol} on {Venue} not published, sent again with the next second")]
    private partial void LogPublicationDeferred(Exception exception, string underlyingSymbol, string venue);
}
