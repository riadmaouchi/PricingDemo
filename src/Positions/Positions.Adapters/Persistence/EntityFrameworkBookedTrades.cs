using Microsoft.EntityFrameworkCore;
using Positions.Entities;
using Positions.UseCases;

namespace Positions.Adapters.Persistence;

public sealed class EntityFrameworkBookedTrades(PositionsDbContext context) : IBookedTrades
{
    private const string Bought = nameof(DeskSide.Buy);

    public IAsyncEnumerable<ClientTradeBooked> ListClientTradesAsync(DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken)
    {
        var (start, end) = (from.ToUniversalTime(), before.ToUniversalTime());
        return context.BookedTrades.AsNoTracking()
            .Where(trade => trade.ExecutedAt >= start && trade.ExecutedAt < end && trade.RequestId != null && trade.RequestId != Guid.Empty)
            .Join(
                context.OptionPositions,
                trade => trade.OptionId,
                position => position.OptionId,
                (trade, position) => new ClientTradeBooked(
                    trade.TradeId,
                    position.UnderlyingSymbol,
                    trade.DeskSide == Bought ? trade.Quantity : -trade.Quantity,
                    trade.Price))
            .AsAsyncEnumerable();
    }
}
