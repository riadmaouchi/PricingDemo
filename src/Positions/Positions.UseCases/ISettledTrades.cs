using Positions.Entities;

namespace Positions.UseCases;

public interface ISettledTrades
{
    Task RecordAsync(IReadOnlyList<SettledTradeLeg> legs, CancellationToken cancellationToken);

    Task<DateTimeOffset?> FirstSettledAtAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<SettledLegBooking>> ListSettledLegsAsync(DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken);

    Task<IReadOnlyList<UnsettledBooking>> ListUnsettledBookingsAsync(DateTimeOffset from, DateTimeOffset before, CancellationToken cancellationToken);

    Task<IReadOnlyList<PositionAgainstItsTrades>> ListPositionsApartFromTheirTradesAsync(CancellationToken cancellationToken);
}
