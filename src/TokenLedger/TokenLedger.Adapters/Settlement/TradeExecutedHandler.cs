using Instruments.Contracts.Products;
using Messaging;
using Quoting.Contracts;
using TokenLedger.Entities;
using TokenLedger.UseCases;

namespace TokenLedger.Adapters.Settlement;

public sealed class TradeExecutedHandler(SettleTrades settlement) : IMessageHandler<TradeExecuted>
{
    public async ValueTask HandleAsync(TradeExecuted message, CancellationToken cancellationToken) =>
        await settlement.SettleAsync(ToSettlement(message), cancellationToken);

    public static TradeSettlement ToSettlement(TradeExecuted trade)
    {
        var underlyingSymbol = trade.UnderlyingSymbol.Trim().ToUpperInvariant();
        return TradeSettlement.WithTheDesk(
            trade.TradeId,
            trade.ClientId,
            string.Equals(trade.Side, "Buy", StringComparison.OrdinalIgnoreCase),
            new DeliveredOption(trade.OptionId, underlyingSymbol, trade.ExpiryDate, trade.Strike, trade.Right),
            trade.Quantity,
            trade.Price * OptionProducts.Of(underlyingSymbol).ContractMultiplier,
            trade.ExecutedAt);
    }
}
