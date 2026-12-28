namespace InternalServices;

public sealed class InternalServiceAddresses
{
    public const string ConfigurationSectionName = "InternalServices";

    public Uri InstrumentsGrpc { get; set; } = new("https://instruments-api");

    public Uri PricingParametersGrpc { get; set; } = new("https://pricing-parameters-api");

    public Uri? MarketHistoryGrpc { get; set; }

    public Uri? MarketNewsGrpc { get; set; }

    public Uri? PositionsGrpc { get; set; }

    public Uri? RequestHistoryGrpc { get; set; }

    public TimeSpan CallDeadline { get; set; } = TimeSpan.FromSeconds(5);
}
