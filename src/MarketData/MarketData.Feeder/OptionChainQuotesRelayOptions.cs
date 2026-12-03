namespace MarketData.Feeder;

public sealed class OptionChainQuotesRelayOptions
{
    public TimeSpan PublicationInterval { get; set; } = TimeSpan.FromMilliseconds(250);
}
