namespace Pricing.UseCases;

public sealed class PricingReferenceDataUnavailableException : Exception
{
    public PricingReferenceDataUnavailableException()
    {
    }

    public PricingReferenceDataUnavailableException(string message)
        : base(message)
    {
    }

    public PricingReferenceDataUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
