using MessagePack;
using MessagePack.Resolvers;

namespace Messaging;

public sealed class MessagePackMessageSerializer(IEnumerable<IFormatterResolver> generatedFormatters) : IMessageSerializer
{
    private readonly MessagePackSerializerOptions serializerOptions =
        MessagePackSerializerOptions.Standard.WithResolver(CompositeResolver.Create([.. generatedFormatters, StandardResolver.Instance]));

    public byte[] Serialize<TMessage>(TMessage message) => MessagePackSerializer.Serialize(message, serializerOptions);

    public TMessage Deserialize<TMessage>(ReadOnlyMemory<byte> payload) => MessagePackSerializer.Deserialize<TMessage>(payload, serializerOptions);
}
