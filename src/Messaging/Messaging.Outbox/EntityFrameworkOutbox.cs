using Microsoft.EntityFrameworkCore;

namespace Messaging.Outbox;

public sealed class EntityFrameworkOutbox<TDbContext>(TDbContext dbContext, MessageSerializers serializers, TimeProvider timeProvider) : IOutbox
    where TDbContext : DbContext
{
    public void Enqueue<TMessage>(Topic topic, string key, TMessage message) =>
        dbContext.Set<OutboxMessage>().Add(new OutboxMessage
        {
            Id = Guid.CreateVersion7(),
            TopicName = topic.Name,
            Guarantee = topic.Guarantee,
            MessageKey = key,
            Payload = serializers.For(topic).Serialize(message),
            Headers = new Dictionary<string, string>(TraceContextPropagation.CaptureCurrentTraceHeaders()),
            OccurredAt = timeProvider.GetUtcNow(),
        });
}
