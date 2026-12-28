using TokenLedger.Entities;

namespace TokenLedger.UseCases;

public readonly record struct Expiry(string UnderlyingSymbol, DateOnly Date);

public interface IDeliveryPrices
{
    Task<decimal?> FindAsync(Expiry expiry, CancellationToken cancellationToken);
}

public interface IOptionTerms
{
    DateTimeOffset ExpiresAt(Expiry expiry);

    decimal UnitsPerContract(string underlyingSymbol);
}

public interface IExpiredHoldings
{
    Task<IReadOnlyList<OptionHolding>> ListOfClientsAsync(DateOnly expiringUntil, CancellationToken cancellationToken);

    Task<decimal?> FindDeliveryPriceAsync(Expiry expiry, CancellationToken cancellationToken);

    Task KeepDeliveryPriceAsync(Expiry expiry, decimal deliveryPrice, CancellationToken cancellationToken);

    Task<bool> CloseAgainstPaymentAsync(ExpiryResult result, DateTimeOffset now, CancellationToken cancellationToken);
}

public sealed class SettleExpiredOptions(IExpiredHoldings holdings, IDeliveryPrices deliveryPrices, IOptionTerms terms, ReadSettlementOpening opening, TimeProvider timeProvider)
{
    public static readonly TimeSpan DeliveryPricePublicationDelay = TimeSpan.FromMinutes(15);

    public async Task<int> SettleAsync(CancellationToken cancellationToken)
    {
        if (!(await opening.ReadAsync(cancellationToken)).IsOpen)
        {
            return 0;
        }

        var now = timeProvider.GetUtcNow();
        var expired = (await holdings.ListOfClientsAsync(DateOnly.FromDateTime(now.UtcDateTime), cancellationToken))
            .GroupBy(holding => new Expiry(holding.Option.UnderlyingSymbol, holding.Option.ExpiryDate))
            .Where(expiry => now >= terms.ExpiresAt(expiry.Key) + DeliveryPricePublicationDelay);
        var settled = 0;
        foreach (var expiry in expired)
        {
            if (await DeliveryPriceOfAsync(expiry.Key, cancellationToken) is not { } deliveryPrice)
            {
                continue;
            }

            foreach (var holding in expiry)
            {
                var result = ExpiryResult.Of(holding, deliveryPrice, terms.UnitsPerContract(expiry.Key.UnderlyingSymbol));
                if (await holdings.CloseAgainstPaymentAsync(result, now, cancellationToken))
                {
                    settled++;
                }
            }
        }

        return settled;
    }

    private async Task<decimal?> DeliveryPriceOfAsync(Expiry expiry, CancellationToken cancellationToken)
    {
        if (await holdings.FindDeliveryPriceAsync(expiry, cancellationToken) is { } kept)
        {
            return kept;
        }

        if (await deliveryPrices.FindAsync(expiry, cancellationToken) is not { } published)
        {
            return null;
        }

        await holdings.KeepDeliveryPriceAsync(expiry, published, cancellationToken);
        return await holdings.FindDeliveryPriceAsync(expiry, cancellationToken);
    }
}
