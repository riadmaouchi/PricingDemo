using MarketData.Contracts;
using MarketHistory.Entities;
using MarketHistory.UseCases;
using Messaging;

namespace MarketHistory.Adapters.MessageHandlers;

public sealed class VenueSpotTickRecording(RecordMarket recording) : IMessageHandler<VenueSpotTick>
{
    public async ValueTask HandleAsync(VenueSpotTick message, CancellationToken cancellationToken) =>
        await recording.RecordSpotTickAsync(message.UnderlyingSymbol, message.Venue, message.Price, message.QuotedAt, cancellationToken);
}

public sealed class OptionChainQuotesRecording(RecordMarket recording) : IMessageHandler<OptionChainQuotesTick>
{
    public async ValueTask HandleAsync(OptionChainQuotesTick message, CancellationToken cancellationToken) =>
        await recording.RecordOptionChainAsync(
            message.UnderlyingSymbol,
            message.ExpiryDate,
            message.Venue,
            message.QuotedAt,
            [.. message.Quotes.Select(line => new OptionQuoteLine(line.VenueSymbol, line.Strike, line.Right, line.BidPrice, line.AskPrice, line.MarkPrice, line.MarkImpliedVolatility, line.QuotedAt, line.BidAmount, line.AskAmount))],
            RecordedForward.Of(message.ForwardPrice, message.ForwardIndexPrice, message.IsForwardFuturesPrice),
            cancellationToken);
}

public sealed class VenueTradedSecondRecording(RecordMarket recording) : IMessageHandler<VenueTradedSecond>
{
    public async ValueTask HandleAsync(VenueTradedSecond message, CancellationToken cancellationToken) =>
        await recording.RecordTradedSecondAsync(
            message.UnderlyingSymbol,
            message.Venue,
            message.StartsAt,
            message.Volume,
            message.Low,
            message.High,
            message.VolumeWeightedPrice,
            message.TradeCount,
            cancellationToken);
}
