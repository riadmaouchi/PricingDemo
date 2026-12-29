namespace Messaging.RabbitMq;

public sealed class RabbitMqTransportOptions
{
    public string ConnectionString { get; set; } = "amqp://guest:guest@localhost:5672";

    public int QueueReplicas { get; set; } = 1;

    public TimeSpan DurableRetention { get; set; } = TimeSpan.FromDays(7);

    public long HistorySegmentBytes { get; set; } = 20_000_000;

    public TimeSpan LatestValueLifetime { get; set; } = TimeSpan.FromSeconds(5);

    public TimeSpan UnusedLatestValueQueueLifetime { get; set; } = TimeSpan.FromMinutes(5);

    public ushort UnacknowledgedMessages { get; set; } = 100;

    public TimeSpan Heartbeat { get; set; } = TimeSpan.FromSeconds(15);
}
