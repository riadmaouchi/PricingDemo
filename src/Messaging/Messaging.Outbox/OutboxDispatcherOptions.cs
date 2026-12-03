namespace Messaging.Outbox;

public sealed class OutboxDispatcherOptions
{
    public TimeSpan PollingInterval { get; set; } = TimeSpan.FromMilliseconds(250);

    public int BatchSize { get; set; } = 100;
}
