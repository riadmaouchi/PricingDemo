namespace Messaging.Outbox;

public sealed class OutboxDispatcherOptions
{
    public TimeSpan PollingInterval { get; set; } = TimeSpan.FromMilliseconds(250);

    public int BatchSize { get; set; } = 100;

    public TimeSpan DispatchedRetention { get; set; } = TimeSpan.FromDays(7);

    public TimeSpan PurgeInterval { get; set; } = TimeSpan.FromHours(1);
}
