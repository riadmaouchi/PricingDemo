using Messaging;

namespace PricingParameters.Contracts;

public static class PricingParametersTopics
{
    public static readonly Topic UnderlyingPricingParametersChanged = new("pricing-parameters.underlying-parameters-changed", DeliveryGuarantee.Durable);
}
