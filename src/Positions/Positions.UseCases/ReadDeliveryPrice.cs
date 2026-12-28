namespace Positions.UseCases;

public sealed class ReadDeliveryPrice(IDeliveryPrices deliveryPrices, IOptionExpirySchedule expirySchedule, TimeProvider timeProvider)
{
    public async Task<decimal?> FindAsync(string underlyingSymbol, DateOnly expiryDate, CancellationToken cancellationToken) =>
        timeProvider.GetUtcNow() < expirySchedule.ExpiresAt(underlyingSymbol, expiryDate)
            ? null
            : await deliveryPrices.FindAsync(underlyingSymbol, expiryDate, cancellationToken);
}
