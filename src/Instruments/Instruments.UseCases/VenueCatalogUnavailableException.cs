namespace Instruments.UseCases;

public sealed class VenueCatalogUnavailableException(string venueName, Exception cause)
    : Exception($"The {venueName} catalog did not answer in time", cause)
{
    public string VenueName { get; } = venueName;
}
