using StackExchange.Redis;
using TraderAgent.UseCases;

namespace TraderAgent.Adapters.DeskState;

public sealed class ValkeyAgentSwitch(IConnectionMultiplexer valkey) : IAgentSwitch
{
    public static RedisKey KeyOf(string trader) => $"desk:agent:switched-off:{trader}";

    public Task<bool> IsOffAsync(string trader) => valkey.GetDatabase().KeyExistsAsync(KeyOf(trader));

    public Task SwitchAsync(string trader, bool isOff) =>
        isOff ? valkey.GetDatabase().StringSetAsync(KeyOf(trader), "off") : valkey.GetDatabase().KeyDeleteAsync(KeyOf(trader));
}
