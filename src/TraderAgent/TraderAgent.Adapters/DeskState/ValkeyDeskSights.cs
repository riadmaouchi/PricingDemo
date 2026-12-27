using System.Text.Json;
using StackExchange.Redis;
using TraderAgent.Entities;
using TraderAgent.UseCases;

namespace TraderAgent.Adapters.DeskState;

public sealed class ValkeyDeskSights(IConnectionMultiplexer valkey, TimeSpan kept) : IDeskSights
{
    public static RedisKey KeyOf(string trader) => $"desk:agent:sight:{trader}";

    public async Task<DeskSight?> ReadAsync(string trader)
    {
        var sight = await valkey.GetDatabase().StringGetAsync(KeyOf(trader));
        return sight.IsNull ? null : JsonSerializer.Deserialize<DeskSight>(sight.ToString());
    }

    public Task KeepAsync(string trader, DeskSight sight) => valkey.GetDatabase().StringSetAsync(KeyOf(trader), JsonSerializer.Serialize(sight), kept);
}
