using Messaging;

namespace Quoting.Contracts;

public sealed record TradeExecuted(
    Guid TradeId,
    Guid RequestId,
    string ClientId,
    Guid OptionId,
    string UnderlyingSymbol,
    DateOnly ExpiryDate,
    decimal Strike,
    string Right,
    string Side,
    decimal Quantity,
    decimal Price,
    long QuoteVersion,
    DateTimeOffset ExecutedAt);

public static class QuotingTopics
{
    public static readonly Topic TradesExecuted = new("quoting.trades-executed", DeliveryGuarantee.Durable);

    public static readonly Topic RequestsSettled = new("quoting.requests-settled", DeliveryGuarantee.Durable);
}
