namespace MarketData.Adapters.Sources.OptionQuotes;

public enum OptionQuoteDelivery
{
    RealTime,
    Polling,
}

public sealed class OptionQuoteSourceOptions
{
    public OptionQuoteDelivery Delivery { get; set; } = OptionQuoteDelivery.RealTime;

    public Uri WebSocketAddress { get; set; } = new("wss://www.deribit.com/ws/api/v2");

    public TimeSpan PollingInterval { get; set; } = TimeSpan.FromSeconds(5);

    public TimeSpan ReconnectionDelay { get; set; } = TimeSpan.FromSeconds(2);

    public TimeSpan KeepAliveInterval { get; set; } = TimeSpan.FromSeconds(15);

    public TimeSpan ApplicationPingInterval { get; set; } = TimeSpan.FromSeconds(20);

    public TimeSpan SilenceTimeout { get; set; } = TimeSpan.FromSeconds(60);

    public TimeSpan ConnectionSpacing { get; set; } = TimeSpan.FromMilliseconds(500);

    public int ChannelsPerSubscription { get; set; } = 400;

    public int ChannelsPerConnection { get; set; } = 1000;

    public int BufferedUpdates { get; set; } = 10_000;
}
