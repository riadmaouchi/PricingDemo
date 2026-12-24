using System.Text.Json;

namespace TraderAgent.Adapters.Model;

public sealed record KeptConversation(string AgentRevision, JsonElement Session)
{
    private static readonly JsonSerializerOptions Wire = new(JsonSerializerDefaults.Web);

    public static JsonElement? SessionOf(string? kept, string agentRevision) =>
        kept is not null && JsonSerializer.Deserialize<KeptConversation>(kept, Wire) is { } conversation && conversation.AgentRevision == agentRevision
            ? conversation.Session
            : null;

    public override string ToString() => JsonSerializer.Serialize(this, Wire);
}
