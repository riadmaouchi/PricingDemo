using PricingParameters.Entities;

namespace PricingParameters.UseCases;

public interface IPricingParametersChangeNotifier
{
    void NotifyChanged(UnderlyingPricingParameters parameters);
}
