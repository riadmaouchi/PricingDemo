using System.Globalization;
using StackExchange.Redis;
using TraderAgent.UseCases;

namespace TraderAgent.Adapters.DeskState;

public sealed class ValkeyTraderConversations(IConnectionMultiplexer valkey, TimeSpan retention) : ITraderConversations
{
    public static RedisKey KeyOf(string trader, DateOnly day) =>
        string.Create(CultureInfo.InvariantCulture, $"desk:agent:conversations:{trader}:{day:yyyy-MM-dd}");

    public async Task<string?> ReadAsync(string trader, DateOnly day) => await valkey.GetDatabase().StringGetAsync(KeyOf(trader, day));

    public Task KeepAsync(string trader, DateOnly day, string conversation) =>
        valkey.GetDatabase().StringSetAsync(KeyOf(trader, day), conversation, retention);
}
