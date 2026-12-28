using Positions.Entities;

namespace Positions.UseCases;

public interface IPositionBook
{
    Task<bool> HasBookedAsync(Guid tradeId, CancellationToken cancellationToken);

    Task<OptionPosition?> FindAsync(Guid optionId, CancellationToken cancellationToken);

    Task SaveAsync(OptionPosition position, BookedTrade trade, CancellationToken cancellationToken);

    Task<IReadOnlyList<OptionPosition>> ListAsync(string? underlyingSymbol, CancellationToken cancellationToken);

    Task<IReadOnlyList<OptionMovement>> ListMovementsAsync(DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);
}

public sealed class TradeAlreadyBookedException(Guid tradeId) : Exception($"Trade {tradeId} is already booked.");

public sealed class ConcurrentBookingException(Guid optionId) : Exception($"Position of option {optionId} was booked meanwhile by another instance.");
