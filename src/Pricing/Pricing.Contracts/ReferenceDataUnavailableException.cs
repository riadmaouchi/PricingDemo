namespace Pricing.Contracts;

[GenerateSerializer]
[Alias("Pricing.ReferenceDataUnavailableException")]
public sealed class ReferenceDataUnavailableException : Exception
{
    public ReferenceDataUnavailableException()
    {
    }

    public ReferenceDataUnavailableException(string message)
        : base(message)
    {
    }

    public ReferenceDataUnavailableException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}
