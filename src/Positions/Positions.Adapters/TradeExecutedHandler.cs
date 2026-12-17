using Messaging;
using Positions.Entities;
using Positions.UseCases;
using Quoting.Contracts;

namespace Positions.Adapters;

public sealed class TradeExecutedHandler(BookExecutedTrade booking) : IMessageHandler<TradeExecuted>
{
    public async ValueTask HandleAsync(TradeExecuted message, CancellationToken cancellationToken) =>
        await booking.BookAsync(ToBookedTrade(message), cancellationToken);

    public static BookedTrade ToBookedTrade(TradeExecuted trade) =>
        new(
            trade.TradeId,
            new PositionedOption(
                trade.OptionId,
                trade.UnderlyingSymbol.Trim().ToUpperInvariant(),
                trade.ExpiryDate,
                trade.Strike,
                string.Equals(trade.Right, nameof(OptionRight.Put), StringComparison.OrdinalIgnoreCase) ? OptionRight.Put : OptionRight.Call),
            BookedTrade.DeskSideOpposite(trade.Side),
            trade.Quantity,
            trade.Price,
            trade.ExecutedAt,
            new TradeOrigin(trade.RequestId, trade.ClientId, trade.QuoteVersion));
}
