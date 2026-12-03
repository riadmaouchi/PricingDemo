using Pricing.Entities;

namespace Pricing.UseCases;

public interface IUnderlyingPricingParametersCatalog
{
    Task<UnderlyingPricingParameters?> FindCurrentAsync(string underlyingSymbol, CancellationToken cancellationToken);
}
