namespace InternalServices;

public sealed class InternalServiceAddresses
{
    public const string ConfigurationSectionName = "InternalServices";

    public Uri InstrumentsGrpc { get; set; } = new("https://instruments-api");

    public Uri PricingParametersGrpc { get; set; } = new("https://pricing-parameters-api");

    public TimeSpan CallDeadline { get; set; } = TimeSpan.FromSeconds(5);
}
