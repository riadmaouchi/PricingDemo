namespace Messaging.Outbox;

public static class OutboxBatch
{
    public const int FailuresInARowOfAnUnreachableBroker = 3;

    public static async Task<int> SendAsync(IReadOnlyList<OutboxMessage> pending, IMessageTransport transport, TimeProvider timeProvider, Action<OutboxMessage, Exception> onFailure, CancellationToken cancellationToken)
    {
        var dispatched = 0;
        var failuresInARow = 0;
        foreach (var message in pending)
        {
            try
            {
                await transport.SendAsync(ToOutgoingMessage(message), cancellationToken);
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                message.PostponeAfterFailure(timeProvider.GetUtcNow());
                onFailure(message, exception);
                failuresInARow++;
                if (failuresInARow == FailuresInARowOfAnUnreachableBroker)
                {
                    break;
                }

                continue;
            }

            failuresInARow = 0;
            message.DispatchedAt = timeProvider.GetUtcNow();
            dispatched++;
        }

        return dispatched;
    }

    private static OutgoingMessage ToOutgoingMessage(OutboxMessage message) =>
        new(
            new Topic(message.TopicName, message.Guarantee),
            message.MessageKey,
            message.Id.ToString(),
            message.Payload,
            message.Headers);
}
