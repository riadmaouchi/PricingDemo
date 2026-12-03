namespace Messaging.Outbox;

public interface IOutbox
{
    void Enqueue<TMessage>(Topic topic, string key, TMessage message);
}
