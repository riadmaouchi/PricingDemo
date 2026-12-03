namespace Messaging;

public enum PayloadFormat
{
    Json,
    MessagePack,
}

public sealed record Topic(string Name, DeliveryGuarantee Guarantee, PayloadFormat Format = PayloadFormat.Json);
