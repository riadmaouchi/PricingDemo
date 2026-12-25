using Instruments.Contracts.Products;
using Messaging;
using Positions.Entities;
using Positions.UseCases;
using Quoting.Contracts;

namespace Positions.Adapters;

public sealed class TradeExecutedHandler(BookExecutedTrade booking, PositionsMetrics metrics, TimeProvider timeProvider) : IMessageHandler<TradeExecuted>
{
    public async ValueTask HandleAsync(TradeExecuted message, CancellationToken cancellationToken)
    {
        if (await booking.BookAsync(ToBookedTrade(message), cancellationToken) == BookingOutcome.Booked)
        {
            metrics.RecordBookingDelay(timeProvider.GetUtcNow() - message.ExecutedAt);
        }
    }

    public static BookedTrade ToBookedTrade(TradeExecuted trade) =>
        new(
            trade.TradeId,
            new PositionedOption(
                trade.OptionId,
                trade.UnderlyingSymbol.Trim().ToUpperInvariant(),
                trade.ExpiryDate,
                trade.Strike,
                string.Equals(trade.Right, nameof(OptionRight.Put), StringComparison.OrdinalIgnoreCase) ? OptionRight.Put : OptionRight.Call,
                OptionProducts.Of(trade.UnderlyingSymbol).ContractMultiplier),
            BookedTrade.DeskSideOpposite(trade.Side),
            trade.Quantity,
            trade.Price,
            trade.ExecutedAt,
            new TradeOrigin(trade.RequestId, trade.ClientId, trade.QuoteVersion));
}
