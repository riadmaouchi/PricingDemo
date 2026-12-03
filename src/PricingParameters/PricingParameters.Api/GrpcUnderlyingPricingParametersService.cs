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
        return new GetUnderlyingPricingParametersResponse
        {
            Parameters = new UnderlyingPricingParameters
            {
                UnderlyingSymbol = parameters.UnderlyingSymbol,
                Volatility = parameters.Volatility,
                RiskFreeRate = parameters.RiskFreeRate,
                DividendYield = parameters.DividendYield,
                Version = parameters.Version,
                UpdatedAt = Timestamp.FromDateTimeOffset(parameters.UpdatedAt),
                ForcesVolatility = parameters.ForcesVolatility,
                ForcesCarry = parameters.ForcesCarry,
            },
        };
    }
}
