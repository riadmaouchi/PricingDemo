using Instruments.Contracts.Products;
using Positions.UseCases;

namespace Positions.Adapters.Settlement;

public sealed class DeliveryPricesByProduct(DeribitDeliveryPrices cryptoDeliveries, FredIndexClosingPrices indexCloses) : IDeliveryPrices
{
    public Task<decimal?> FindAsync(string underlyingSymbol, DateOnly expiryDate, CancellationToken cancellationToken) =>
        OptionProducts.Of(underlyingSymbol).Calendar is null
            ? cryptoDeliveries.FindAsync(underlyingSymbol, expiryDate, cancellationToken)
            : indexCloses.FindAsync(underlyingSymbol, expiryDate, cancellationToken);
}
