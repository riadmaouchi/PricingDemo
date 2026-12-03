using System.Text.Json;
using System.Text.Json.Serialization.Metadata;

namespace Messaging;

public sealed class JsonMessageSerializer : IMessageSerializer
{
    private readonly JsonSerializerOptions serializerOptions;

    public JsonMessageSerializer(IEnumerable<IJsonTypeInfoResolver> messageContracts)
    {
        serializerOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web) { TypeInfoResolver = JsonTypeInfoResolver.Combine([.. messageContracts]) };
        serializerOptions.MakeReadOnly();
    }

    public byte[] Serialize<TMessage>(TMessage message) => JsonSerializer.SerializeToUtf8Bytes(message, MetadataOf<TMessage>());

    public TMessage Deserialize<TMessage>(ReadOnlyMemory<byte> payload) =>
        JsonSerializer.Deserialize(payload.Span, MetadataOf<TMessage>())
        ?? throw new InvalidOperationException($"Payload cannot be deserialized as {typeof(TMessage).Name}.");

    private JsonTypeInfo<TMessage> MetadataOf<TMessage>() =>
        serializerOptions.TryGetTypeInfo(typeof(TMessage), out var metadata)
            ? (JsonTypeInfo<TMessage>)metadata
            : throw new InvalidOperationException($"{typeof(TMessage).Name} is declared by no message contract; register its JSON context with AddMessageContracts.");
}
