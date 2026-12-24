using Positions.Entities;

namespace Positions.UseCases;

public interface IDeliveryPrices
{
    Task<decimal?> FindAsync(string underlyingSymbol, DateOnly expiryDate, CancellationToken cancellationToken);
}

public sealed class SettleExpiredPositions(
    IPositionBook book,
    IDeliveryPrices deliveryPrices,
    IOptionExpirySchedule expirySchedule,
    BookExecutedTrade booking,
    TimeProvider timeProvider)
{
    public static readonly TimeSpan DeliveryPricePublicationDelay = TimeSpan.FromMinutes(15);

    public async Task<int> SettleAsync(CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();
        var settled = 0;
        foreach (var position in await book.ListAsync(null, cancellationToken))
        {
            var expiredAt = expirySchedule.ExpiresAt(position.Option.UnderlyingSymbol, position.Option.ExpiryDate);
            if (position.IsFlat || now < expiredAt + DeliveryPricePublicationDelay)
            {
                continue;
            }

            if (await deliveryPrices.FindAsync(position.Option.UnderlyingSymbol, position.Option.ExpiryDate, cancellationToken) is not { } deliveryPrice)
            {
                continue;
            }

            if (await booking.BookAsync(ExpirySettlement.SettlementOf(position, deliveryPrice, expiredAt), cancellationToken) == BookingOutcome.Booked)
            {
                settled++;
            }
        }

        return settled;
    }
}
