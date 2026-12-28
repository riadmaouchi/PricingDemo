using Instruments.Contracts.Products;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Positions.Entities;
using Positions.UseCases;

namespace Positions.Adapters.Persistence;

public sealed class EntityFrameworkPositionBook(PositionsDbContext context) : IPositionBook
{
    private const string UniqueViolation = "23505";

    public Task<bool> HasBookedAsync(Guid tradeId, CancellationToken cancellationToken) =>
        context.BookedTrades.AsNoTracking().AnyAsync(trade => trade.TradeId == tradeId, cancellationToken);

    public async Task<OptionPosition?> FindAsync(Guid optionId, CancellationToken cancellationToken) =>
        await context.OptionPositions.AsNoTracking().SingleOrDefaultAsync(position => position.OptionId == optionId, cancellationToken) is { } record
            ? ToPosition(record)
            : null;

    public async Task<IReadOnlyList<OptionPosition>> ListAsync(string? underlyingSymbol, CancellationToken cancellationToken) =>
        [.. (await context.OptionPositions.AsNoTracking()
                .Where(position => underlyingSymbol == null || position.UnderlyingSymbol == underlyingSymbol)
                .OrderBy(position => position.UnderlyingSymbol).ThenBy(position => position.ExpiryDate).ThenBy(position => position.Strike).ThenBy(position => position.Right)
                .ToListAsync(cancellationToken))
            .Select(ToPosition)];

    public async Task<IReadOnlyList<OptionMovement>> ListMovementsAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        var start = from.ToUniversalTime();
        var end = to.ToUniversalTime();
        const string bought = nameof(DeskSide.Buy);
        var movements = await context.OptionPositions.AsNoTracking()
            .Select(position => new
            {
                Position = position,
                TradedSinceStart = context.BookedTrades
                    .Where(trade => trade.OptionId == position.OptionId && trade.ExecutedAt >= start)
                    .Sum(trade => (decimal?)(trade.DeskSide == bought ? trade.Quantity : -trade.Quantity)) ?? 0,
                TradedSinceEnd = context.BookedTrades
                    .Where(trade => trade.OptionId == position.OptionId && trade.ExecutedAt >= end)
                    .Sum(trade => (decimal?)(trade.DeskSide == bought ? trade.Quantity : -trade.Quantity)) ?? 0,
                NetPaid = context.BookedTrades
                    .Where(trade => trade.OptionId == position.OptionId && trade.ExecutedAt >= start && trade.ExecutedAt < end)
                    .Sum(trade => (decimal?)((trade.DeskSide == bought ? trade.Quantity : -trade.Quantity) * trade.Price)) ?? 0,
                Trades = context.BookedTrades.Count(trade => trade.OptionId == position.OptionId && trade.ExecutedAt >= start && trade.ExecutedAt < end),
            })
            .Where(movement => movement.Trades > 0 || movement.Position.NetQuantity != movement.TradedSinceEnd)
            .ToListAsync(cancellationToken);
        return
        [
            .. movements.Select(movement => new OptionMovement(
                ToPosition(movement.Position).Option,
                movement.Position.NetQuantity - movement.TradedSinceStart,
                movement.Position.NetQuantity - movement.TradedSinceEnd,
                movement.NetPaid)),
        ];
    }

    public Task SaveAsync(OptionPosition position, BookedTrade trade, CancellationToken cancellationToken) =>
        context.Database.CreateExecutionStrategy().ExecuteAsync(
            (Position: position, Trade: trade),
            (_, booking, token) => SaveInOneTransactionAsync(booking.Position, booking.Trade, token),
            verifySucceeded: null,
            cancellationToken);

    private async Task<bool> SaveInOneTransactionAsync(OptionPosition position, BookedTrade trade, CancellationToken cancellationToken)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);
        try
        {
            context.BookedTrades.Add(new BookedTradeRecord
            {
                TradeId = trade.TradeId,
                OptionId = trade.Option.OptionId,
                DeskSide = trade.DeskSide.ToString(),
                Quantity = trade.Quantity,
                Price = trade.Price,
                ExecutedAt = trade.ExecutedAt,
                RequestId = trade.Origin.RequestId,
                ClientId = trade.Origin.ClientId,
                QuoteVersion = trade.Origin.QuoteVersion,
            });
            await SaveOrExplainAsync(trade.TradeId, position.Option.OptionId, cancellationToken);
            if (position.Version == 1)
            {
                context.OptionPositions.Add(ToRecord(position));
                await SaveOrExplainAsync(trade.TradeId, position.Option.OptionId, cancellationToken);
            }
            else
            {
                var previousVersion = position.Version - 1;
                var updated = await context.OptionPositions
                    .Where(stored => stored.OptionId == position.Option.OptionId && stored.Version == previousVersion)
                    .ExecuteUpdateAsync(
                        setters => setters
                            .SetProperty(stored => stored.NetQuantity, position.NetQuantity)
                            .SetProperty(stored => stored.AverageOpenPrice, position.AverageOpenPrice)
                            .SetProperty(stored => stored.RealizedProfitAndLoss, position.RealizedProfitAndLoss)
                            .SetProperty(stored => stored.TradeCount, position.TradeCount)
                            .SetProperty(stored => stored.LastTradedAt, position.LastTradedAt)
                            .SetProperty(stored => stored.Version, position.Version),
                        cancellationToken);
                if (updated == 0)
                {
                    throw new ConcurrentBookingException(position.Option.OptionId);
                }
            }

            await transaction.CommitAsync(cancellationToken);
            return true;
        }
        finally
        {
            context.ChangeTracker.Clear();
        }
    }

    private async Task SaveOrExplainAsync(Guid tradeId, Guid optionId, CancellationToken cancellationToken)
    {
        try
        {
            await context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException { SqlState: UniqueViolation } violation)
        {
            throw violation.TableName == "booked_trades"
                ? new TradeAlreadyBookedException(tradeId)
                : new ConcurrentBookingException(optionId);
        }
    }

    private static OptionPosition ToPosition(OptionPositionRecord record) =>
        OptionPosition.Restore(
            new PositionedOption(record.OptionId, record.UnderlyingSymbol, record.ExpiryDate, record.Strike, Enum.Parse<OptionRight>(record.Right), OptionProducts.Of(record.UnderlyingSymbol).ContractMultiplier),
            record.NetQuantity,
            record.AverageOpenPrice,
            record.RealizedProfitAndLoss,
            record.TradeCount,
            record.LastTradedAt,
            record.Version);

    private static OptionPositionRecord ToRecord(OptionPosition position) => new()
    {
        OptionId = position.Option.OptionId,
        UnderlyingSymbol = position.Option.UnderlyingSymbol,
        ExpiryDate = position.Option.ExpiryDate,
        Strike = position.Option.Strike,
        Right = position.Option.Right.ToString(),
        NetQuantity = position.NetQuantity,
        AverageOpenPrice = position.AverageOpenPrice,
        RealizedProfitAndLoss = position.RealizedProfitAndLoss,
        TradeCount = position.TradeCount,
        LastTradedAt = position.LastTradedAt,
        Version = position.Version,
    };
}
