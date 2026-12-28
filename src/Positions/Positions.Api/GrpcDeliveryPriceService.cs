using System.Globalization;
using Grpc.Core;
using Positions.Contracts.Grpc;
using Positions.UseCases;

namespace Positions.Api;

public sealed class GrpcDeliveryPriceService(ReadDeliveryPrice deliveryPrices) : DeliveryPriceService.DeliveryPriceServiceBase
{
    public override async Task<FindDeliveryPriceResponse> FindDeliveryPrice(FindDeliveryPriceRequest request, ServerCallContext context)
    {
        if (string.IsNullOrWhiteSpace(request.UnderlyingSymbol) || !DateOnly.TryParseExact(request.ExpiryDate, "O", CultureInfo.InvariantCulture, DateTimeStyles.None, out var expiryDate))
        {
            throw new RpcException(new Status(StatusCode.InvalidArgument, "An underlying and an expiry date such as 2027-01-29 are required."));
        }

        var response = new FindDeliveryPriceResponse();
        if (await deliveryPrices.FindAsync(request.UnderlyingSymbol.Trim().ToUpperInvariant(), expiryDate, context.CancellationToken) is { } price)
        {
            response.Price = price.ToString(CultureInfo.InvariantCulture);
        }

        return response;
    }
}
