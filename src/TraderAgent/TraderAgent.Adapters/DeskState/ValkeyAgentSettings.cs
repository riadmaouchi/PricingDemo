using System.Text.Json;
using System.Text.Json.Serialization;
using StackExchange.Redis;
using TraderAgent.UseCases;

namespace TraderAgent.Adapters.DeskState;

public sealed class ValkeyAgentSettings(IConnectionMultiplexer valkey) : IAgentSettings
{
    public const int RevisionsKept = 50;

    private static readonly JsonSerializerOptions Written = new() { Converters = { new JsonStringEnumConverter() } };

    public static RedisKey KeyOf(string trader) => $"desk:agent:settings:{trader}";

    public async Task<AgentSettingsRevision?> ReadAsync(string trader)
    {
        var latest = await valkey.GetDatabase().ListGetByIndexAsync(KeyOf(trader), -1);
        return latest.IsNull ? null : JsonSerializer.Deserialize<AgentSettingsRevision>(latest.ToString(), Written);
    }

    public async Task KeepAsync(string trader, AgentSettingsRevision revision)
    {
        var transaction = valkey.GetDatabase().CreateTransaction();
        _ = transaction.ListRightPushAsync(KeyOf(trader), JsonSerializer.Serialize(revision, Written));
        _ = transaction.ListTrimAsync(KeyOf(trader), -RevisionsKept, -1);
        await transaction.ExecuteAsync();
    }
}
