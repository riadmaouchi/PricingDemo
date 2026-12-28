namespace Messaging.Outbox;

public sealed class OutboxMessage
{
    public required Guid Id { get; init; }

    public required string TopicName { get; init; }

    public required DeliveryGuarantee Guarantee { get; init; }

    public required string MessageKey { get; init; }

    public required byte[] Payload { get; init; }

    public required Dictionary<string, string> Headers { get; init; }

    public required DateTimeOffset OccurredAt { get; init; }

    public DateTimeOffset? DispatchedAt { get; set; }

    public int FailedAttempts { get; private set; }

    public DateTimeOffset? NextAttemptAt { get; private set; }

    public void PostponeAfterFailure(DateTimeOffset now)
    {
        FailedAttempts++;
        NextAttemptAt = now + MessageConsumption.RedeliveryDelayAfter(FailedAttempts);
    }
}
