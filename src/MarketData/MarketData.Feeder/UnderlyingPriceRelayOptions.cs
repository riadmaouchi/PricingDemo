namespace MarketData.Feeder;

public sealed class UnderlyingPriceRelayOptions
{
    public TimeSpan PublicationInterval { get; set; } = TimeSpan.FromMilliseconds(100);
}
