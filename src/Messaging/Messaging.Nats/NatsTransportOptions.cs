namespace Messaging.Nats;

public sealed class NatsTransportOptions
{
    public int StreamReplicas { get; set; } = 1;

    public TimeSpan StreamMaxAge { get; set; } = TimeSpan.FromDays(7);

    public TimeSpan AcknowledgementTimeout { get; set; } = TimeSpan.FromSeconds(30);

    public int MaximumDeliveryAttempts { get; set; } = 10;

    public TimeSpan RedeliveryDelay { get; set; } = TimeSpan.FromSeconds(1);
}
