namespace Messaging;

public interface IMessageSerializer
{
    byte[] Serialize<TMessage>(TMessage message);

    TMessage Deserialize<TMessage>(ReadOnlyMemory<byte> payload);
}
