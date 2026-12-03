using System.Text.Json.Serialization.Metadata;
using MessagePack;

namespace Messaging;

public sealed class MessageSerializers(JsonMessageSerializer json, MessagePackMessageSerializer messagePack)
{
    public static MessageSerializers Of(params IEnumerable<IJsonTypeInfoResolver> messageContracts) => Of(messageContracts, []);

    public static MessageSerializers Of(IEnumerable<IJsonTypeInfoResolver> messageContracts, IEnumerable<IFormatterResolver> generatedMessagePackFormatters) =>
        new(new JsonMessageSerializer(messageContracts), new MessagePackMessageSerializer(generatedMessagePackFormatters));

    public IMessageSerializer For(Topic topic) => topic.Format == PayloadFormat.MessagePack ? messagePack : json;
}

public sealed record MessageContracts(IJsonTypeInfoResolver JsonMetadata);

public sealed record MessagePackContracts(IFormatterResolver GeneratedFormatters);
