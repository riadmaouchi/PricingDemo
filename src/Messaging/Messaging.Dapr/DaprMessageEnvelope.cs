namespace Messaging.Dapr;

public sealed record DaprMessageEnvelope(string Key, string MessageId, Dictionary<string, string> Headers, byte[] Payload);
