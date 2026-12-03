namespace PricingParameters.Entities;

public sealed class PricingParametersChangeResult
{
    private PricingParametersChangeResult(UnderlyingPricingParameters? parameters, PricingParametersRejection? rejection)
    {
        Parameters = parameters;
        Rejection = rejection;
    }

    public UnderlyingPricingParameters? Parameters { get; }

    public PricingParametersRejection? Rejection { get; }

    public static PricingParametersChangeResult Changed(UnderlyingPricingParameters parameters) => new(parameters, null);

    public static PricingParametersChangeResult Rejected(PricingParametersRejection rejection) => new(null, rejection);
}
