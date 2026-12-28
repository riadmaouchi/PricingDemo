using System.Globalization;
using Grpc.Core;
using InternalServices;
using Positions.Contracts.Grpc;
using TokenLedger.UseCases;

namespace TokenLedger.Adapters.Settlement;

public sealed class DeliveryPricesOfThePositions(DeliveryPriceService.DeliveryPriceServiceClient positions, InternalServiceAddresses addresses, TimeProvider timeProvider) : IDeliveryPrices
{
    public async Task<decimal?> FindAsync(Expiry expiry, CancellationToken cancellationToken)
    {
        var answer = await positions.FindDeliveryPriceAsync(
            new FindDeliveryPriceRequest { UnderlyingSymbol = expiry.UnderlyingSymbol, ExpiryDate = expiry.Date.ToString("O", CultureInfo.InvariantCulture) },
            new CallOptions(deadline: timeProvider.GetUtcNow().UtcDateTime + addresses.CallDeadline, cancellationToken: cancellationToken));
        return answer.HasPrice && decimal.TryParse(answer.Price, NumberStyles.Number, CultureInfo.InvariantCulture, out var price) && price > 0m ? price : null;
    }
}
