using Google.Protobuf.WellKnownTypes;
using Grpc.Core;
using PricingParameters.Contracts.Grpc;
using PricingParameters.UseCases;

namespace PricingParameters.Api;

public sealed class GrpcUnderlyingPricingParametersService(BrowseUnderlyingPricingParameters browse) : UnderlyingPricingParametersService.UnderlyingPricingParametersServiceBase
{
    public override async Task<GetUnderlyingPricingParametersResponse> GetUnderlyingPricingParameters(
        GetUnderlyingPricingParametersRequest request,
        ServerCallContext context)
    {
        var parameters = await browse.FindAsync(request.UnderlyingSymbol, context.CancellationToken)
            ?? throw new RpcException(new Status(StatusCode.NotFound, $"No pricing parameters for {request.UnderlyingSymbol}."));
        var described = new UnderlyingPricingParameters
        {
                UnderlyingSymbol = parameters.UnderlyingSymbol,
                Volatility = parameters.Volatility,
                RiskFreeRate = parameters.RiskFreeRate,
                DividendYield = parameters.DividendYield,
                Version = parameters.Version,
                UpdatedAt = Timestamp.FromDateTimeOffset(parameters.UpdatedAt),
                ForcesVolatility = parameters.ForcesVolatility,
                ForcesCarry = parameters.ForcesCarry,
        };
        described.ExpiryHolds.AddRange(parameters.ExpiryHolds.Select(ExpiryPricingHoldOf));
        return new GetUnderlyingPricingParametersResponse { Parameters = described };
    }

    private static ExpiryPricingHold ExpiryPricingHoldOf(Entities.ExpiryPricingHold hold)
    {
        var described = new ExpiryPricingHold { ExpiryDate = hold.ExpiryDate.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) };
        if (hold.Volatility is { } volatility)
        {
            described.Volatility = volatility;
        }

        if (hold.RiskFreeRate is { } riskFreeRate)
        {
            described.RiskFreeRate = riskFreeRate;
        }

        if (hold.DividendYield is { } dividendYield)
        {
            described.DividendYield = dividendYield;
        }

        return described;
    }
}
