using Grpc.Core;
using InternalServices;
using Pricing.UseCases;
using PricingParameters.Contracts.Grpc;

namespace Pricing.Adapters.Catalogs;

public sealed class GrpcUnderlyingPricingParametersCatalog(
    UnderlyingPricingParametersService.UnderlyingPricingParametersServiceClient client,
    InternalServiceAddresses addresses,
    TimeProvider timeProvider) : IUnderlyingPricingParametersCatalog
{
    public async Task<Entities.UnderlyingPricingParameters?> FindCurrentAsync(string underlyingSymbol, CancellationToken cancellationToken)
    {
        try
        {
            var response = await client.GetUnderlyingPricingParametersAsync(
                new GetUnderlyingPricingParametersRequest { UnderlyingSymbol = underlyingSymbol },
                deadline: timeProvider.GetUtcNow().UtcDateTime.Add(addresses.CallDeadline),
                cancellationToken: cancellationToken);
            var parameters = response.Parameters;
            return new Entities.UnderlyingPricingParameters(parameters.Volatility, parameters.RiskFreeRate, parameters.DividendYield, parameters.Version, parameters.ForcesVolatility, parameters.ForcesCarry)
            {
                ExpiryHolds = [.. parameters.ExpiryHolds.Select(hold => new Entities.ExpiryPricingHold(
                    DateOnly.ParseExact(hold.ExpiryDate, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
                    hold.HasVolatility ? hold.Volatility : null,
                    hold.HasRiskFreeRate ? hold.RiskFreeRate : null,
                    hold.HasDividendYield ? hold.DividendYield : null))],
            };
        }
        catch (RpcException exception) when (exception.StatusCode == StatusCode.NotFound)
        {
            return null;
        }
        catch (RpcException exception)
        {
            throw new PricingReferenceDataUnavailableException($"Pricing parameters of {underlyingSymbol} unavailable: {exception.StatusCode} {exception.Status.Detail}");
        }
    }
}
