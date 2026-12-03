namespace Gateway.OptionChainStreaming;

public sealed class OptionChainFeedsOptions
{
    public TimeSpan MinimumReconnectionDelay { get; set; } = TimeSpan.FromMilliseconds(200);

    public TimeSpan MaximumReconnectionDelay { get; set; } = TimeSpan.FromSeconds(10);
}
