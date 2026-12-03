namespace Messaging;

public sealed record OutgoingMessage(
    Topic Topic,
    string Key,
    string MessageId,
    ReadOnlyMemory<byte> Payload,
    IReadOnlyDictionary<string, string> Headers);
