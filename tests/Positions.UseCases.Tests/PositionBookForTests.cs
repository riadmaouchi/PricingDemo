using Positions.Entities;

namespace Positions.UseCases.Tests;

internal sealed class PositionBookForTests : IPositionBook
{
    private readonly Dictionary<Guid, OptionPosition> positions = [];
    private readonly HashSet<Guid> bookedTrades = [];

    public IReadOnlyList<OptionMovement> Movements { get; init; } = [];

    public List<(DateTimeOffset From, DateTimeOffset To)> PeriodsRead { get; } = [];

    public int ConcurrentBookingsToSimulate { get; set; }

    public bool AnotherInstanceBooksTheSameTradeFirst { get; set; }

    public Task<bool> HasBookedAsync(Guid tradeId, CancellationToken cancellationToken) => Task.FromResult(bookedTrades.Contains(tradeId));

    public Task<OptionPosition?> FindAsync(Guid optionId, CancellationToken cancellationToken) =>
        Task.FromResult(positions.TryGetValue(optionId, out var stored)
            ? OptionPosition.Restore(stored.Option, stored.NetQuantity, stored.AverageOpenPrice, stored.RealizedProfitAndLoss, stored.TradeCount, stored.LastTradedAt, stored.Version)
            : null);

    public Task SaveAsync(OptionPosition position, BookedTrade trade, CancellationToken cancellationToken)
    {
        if (AnotherInstanceBooksTheSameTradeFirst)
        {
            throw new TradeAlreadyBookedException(trade.TradeId);
        }

        if (ConcurrentBookingsToSimulate > 0)
        {
            ConcurrentBookingsToSimulate--;
            throw new ConcurrentBookingException(position.Option.OptionId);
        }

        positions[position.Option.OptionId] = position;
        bookedTrades.Add(trade.TradeId);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<OptionMovement>> ListMovementsAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        PeriodsRead.Add((from, to));
        return Task.FromResult(Movements);
    }

    public Task<IReadOnlyList<OptionPosition>> ListAsync(string? underlyingSymbol, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<OptionPosition>>([.. positions.Values.Where(position => underlyingSymbol is null || position.Option.UnderlyingSymbol == underlyingSymbol)]);
}
