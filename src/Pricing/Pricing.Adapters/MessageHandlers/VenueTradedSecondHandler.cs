using MarketData.Contracts;
using Messaging;

namespace Pricing.Adapters.MessageHandlers;

public sealed class VenueTradedSecondHandler(MarketDataIngestion ingestion) : IMessageHandler<VenueTradedSecond>
{
    public ValueTask HandleAsync(VenueTradedSecond message, CancellationToken cancellationToken)
    {
        _ = ingestion.TradedSeconds.Offer((message.UnderlyingSymbol, message.Venue, message.StartsAt), message);
        return ValueTask.CompletedTask;
    }
}
