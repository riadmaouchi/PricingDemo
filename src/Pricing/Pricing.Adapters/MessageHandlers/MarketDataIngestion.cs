using MarketData.Contracts;
using Messaging;
using Microsoft.Extensions.Logging;
using Pricing.Contracts;

namespace Pricing.Adapters.MessageHandlers;

public sealed partial class MarketDataIngestion
{
    private readonly ILogger<MarketDataIngestion> logger;

    public MarketDataIngestion(IGrainFactory grainFactory, ILogger<MarketDataIngestion> logger)
    {
        this.logger = logger;
        SpotTicks = new LatestValuePerKey<(string Underlying, string Venue), VenueSpotTick>(
            (_, tick) => grainFactory.GetGrain<IUnderlyingGrain>(tick.UnderlyingSymbol).QuoteVenueSpotAsync(tick.Venue, tick.Price, tick.QuotedAt),
            (key, exception) => LogDeliveryFailed(exception, key.Underlying, key.Venue));
        TradedSeconds = new LatestValuePerKey<(string Underlying, string Venue, DateTimeOffset StartsAt), VenueTradedSecond>(
            (_, second) => grainFactory.GetGrain<IUnderlyingGrain>(second.UnderlyingSymbol).RecordVenueTradedSecondAsync(
                new TradedSecondReading(second.Venue, second.StartsAt, second.Volume, second.Low, second.High, second.VolumeWeightedPrice, second.TradeCount)),
            (key, exception) => LogDeliveryFailed(exception, key.Underlying, key.Venue));
        ChainQuotes = new LatestValuePerKey<(string Underlying, DateOnly ExpiryDate, string Venue), OptionChainQuotesTick>(
            (_, tick) => grainFactory.GetGrain<IUnderlyingGrain>(tick.UnderlyingSymbol).QuoteOptionChainMarketAsync(tick.ExpiryDate, OptionChainQuotesTickHandler.ToMarketQuotes(tick)),
            (key, exception) => LogDeliveryFailed(exception, $"{key.Underlying} {key.ExpiryDate}", key.Venue));
    }

    public LatestValuePerKey<(string Underlying, string Venue), VenueSpotTick> SpotTicks { get; }

    public LatestValuePerKey<(string Underlying, DateOnly ExpiryDate, string Venue), OptionChainQuotesTick> ChainQuotes { get; }

    public LatestValuePerKey<(string Underlying, string Venue, DateTimeOffset StartsAt), VenueTradedSecond> TradedSeconds { get; }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Market data of {Instrument} from {Venue} not delivered to its grain; the next tick replaces it")]
    private partial void LogDeliveryFailed(Exception exception, string instrument, string venue);
}
