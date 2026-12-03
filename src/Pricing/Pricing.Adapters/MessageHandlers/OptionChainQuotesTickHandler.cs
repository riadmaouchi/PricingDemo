using MarketData.Contracts;
using Messaging;
using Pricing.Contracts;

namespace Pricing.Adapters.MessageHandlers;

public sealed class OptionChainQuotesTickHandler(IGrainFactory grainFactory) : IMessageHandler<OptionChainQuotesTick>
{
    public async ValueTask HandleAsync(OptionChainQuotesTick message, CancellationToken cancellationToken) =>
        await grainFactory.GetGrain<IUnderlyingGrain>(message.UnderlyingSymbol)
            .QuoteOptionChainMarketAsync(message.ExpiryDate, ToMarketQuotes(message));

    public static OptionChainMarketQuotes ToMarketQuotes(OptionChainQuotesTick message) =>
        new(message.Venue, message.QuotedAt, [.. message.Quotes.Select(line => new OptionMarketQuoteLine(
            (double)line.Strike,
            line.Right == "Put" ? OptionRightCode.Put : OptionRightCode.Call,
            line.BidPrice is { } bid ? (double)bid : double.NaN,
            line.AskPrice is { } ask ? (double)ask : double.NaN,
            line.MarkImpliedVolatility ?? double.NaN,
            line.BidAmount is { } bidAmount ? (double)bidAmount : double.NaN,
            line.AskAmount is { } askAmount ? (double)askAmount : double.NaN,
            line.QuotedAt ?? message.QuotedAt,
            line.VenueSymbol))],
            message is { ForwardPrice: > 0, ForwardIndexPrice: > 0 }
                ? new VenueForwardLine((double)message.ForwardPrice.Value, (double)message.ForwardIndexPrice.Value, message.IsForwardFuturesPrice, message.QuotedAt)
                : null);
}
