using Microsoft.EntityFrameworkCore;
using Npgsql;
using Positions.Entities;
using Positions.UseCases;

namespace Positions.Adapters.Persistence;

public sealed class EntityFrameworkSettledTrades(PositionsDbContext context) : ISettledTrades
{
    private const string Bought = nameof(DeskSide.Buy);

    public async Task RecordAsync(IReadOnlyList<SettledTradeLeg> legs, CancellationToken cancellationToken)
    {
        var requestId = legs[0].RequestId;
        if (await context.SettledTradeLegs.AsNoTracking().AnyAsync(leg => leg.RequestId == requestId, cancellationToken))
        {
            return;
        }

        context.SettledTradeLegs.AddRange(legs.Select(leg => new SettledTradeLegRecord
        {
            RequestId = leg.RequestId,
            OptionId = leg.OptionId,
            DeskQuantity = leg.DeskQuantity,
            SettledAt = leg.SettledAt.ToUniversalTime(),
        }));
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            context.ChangeTracker.Clear();
        }
    }

    public Task<DateTimeOffset?> FirstSettledAtAsync(CancellationToken cancellationToken) =>
        context.SettledTradeLegs.AsNoTracking().MinAsync(leg => (DateTimeOffset?)leg.SettledAt, cancellationToken);

    public async Task<IReadOnlyList<SettledLegBooking>> ListSettledLegsAsync(DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken) =>
        await context.SettledTradeLegs.AsNoTracking()
            .Where(leg => leg.SettledAt >= from && leg.SettledAt < before)
            .Select(leg => new SettledLegBooking(
                leg.RequestId,
                leg.OptionId,
                leg.DeskQuantity,
                context.BookedTrades.Any(trade => trade.RequestId == leg.RequestId && trade.OptionId == leg.OptionId)
                    ? context.BookedTrades
                        .Where(trade => trade.RequestId == leg.RequestId && trade.OptionId == leg.OptionId)
                        .Sum(trade => trade.DeskSide == Bought ? trade.Quantity : -trade.Quantity)
                    : null))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<UnsettledBooking>> ListUnsettledBookingsAsync(DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken) =>
        await context.BookedTrades.AsNoTracking()
            .Where(trade => trade.ExecutedAt >= from && trade.ExecutedAt < before && trade.RequestId != null && trade.RequestId != Guid.Empty)
            .Where(trade => !context.SettledTradeLegs.Any(leg => leg.RequestId == trade.RequestId && leg.OptionId == trade.OptionId))
            .GroupBy(trade => new { trade.RequestId, trade.OptionId })
            .Select(booking => new UnsettledBooking(booking.Key.RequestId!.Value, booking.Key.OptionId, booking.Sum(trade => trade.DeskSide == Bought ? trade.Quantity : -trade.Quantity)))
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<PositionAgainstItsTrades>> ListPositionsApartFromTheirTradesAsync(CancellationToken cancellationToken) =>
        await context.OptionPositions.AsNoTracking()
            .Select(position => new
            {
                position.OptionId,
                position.NetQuantity,
                TradedQuantity = context.BookedTrades
                    .Where(trade => trade.OptionId == position.OptionId)
                    .Sum(trade => trade.DeskSide == Bought ? trade.Quantity : -trade.Quantity),
            })
            .Where(position => position.NetQuantity != position.TradedQuantity)
            .Select(position => new PositionAgainstItsTrades(position.OptionId, position.NetQuantity, position.TradedQuantity))
            .ToListAsync(cancellationToken);
}
