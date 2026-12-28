using System.Text.Json;
using System.Text.Json.Serialization;
using Messaging;

namespace RequestHistory.Contracts;

public sealed record DeskDecisionTaken(
    Guid DecisionId,
    DateTimeOffset DecidedAt,
    string DecidedBy,
    string Kind,
    string? UnderlyingSymbol,
    DateOnly? ExpiryDate,
    string Before,
    string After,
    string? Reason);

public static class DeskDecisionTopics
{
    public static readonly Topic DecisionsTaken = new("desk.decisions-taken", DeliveryGuarantee.Durable);
}

[JsonSourceGenerationOptions(JsonSerializerDefaults.Web, UseStringEnumConverter = true)]
[JsonSerializable(typeof(DeskDecisionTaken))]
public sealed partial class DeskDecisionMessagesJsonContext : JsonSerializerContext;
