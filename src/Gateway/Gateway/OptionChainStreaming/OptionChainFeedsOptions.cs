namespace Gateway.OptionChainStreaming;

public sealed class OptionChainFeedsOptions
{
    public TimeSpan MinimumReconnectionDelay { get; set; } = TimeSpan.FromMilliseconds(200);

    public TimeSpan MaximumReconnectionDelay { get; set; } = TimeSpan.FromSeconds(10);

    public TimeSpan ReconnectionDelayAfter(int consecutiveFailures, double jitter)
    {
        var exponentialDelay = MinimumReconnectionDelay * Math.Pow(2, Math.Min(consecutiveFailures, 10));
        var cappedDelay = exponentialDelay < MaximumReconnectionDelay ? exponentialDelay : MaximumReconnectionDelay;
        return cappedDelay * (0.5 + (jitter * 0.5));
    }
}
