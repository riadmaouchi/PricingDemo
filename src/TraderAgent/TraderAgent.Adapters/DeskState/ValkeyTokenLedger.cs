using System.Globalization;
using StackExchange.Redis;
using TraderAgent.UseCases;

namespace TraderAgent.Adapters.DeskState;

public sealed class ValkeyTokenLedger(IConnectionMultiplexer valkey) : ITokenLedger
{
    private const string AddAndKeep = """
        local spent = redis.call('INCRBY', KEYS[1], ARGV[1])
        redis.call('EXPIRE', KEYS[1], ARGV[2])
        return spent
        """;

    public static readonly TimeSpan Kept = TimeSpan.FromDays(2);

    public static RedisKey KeyOf(string trader, DateOnly day) =>
        string.Create(CultureInfo.InvariantCulture, $"desk:agent:tokens:{trader}:{day:yyyy-MM-dd}");

    public async Task<long> SpentAsync(string trader, DateOnly day) => (long)await valkey.GetDatabase().StringGetAsync(KeyOf(trader, day));

    public async Task<long> SpendAsync(string trader, DateOnly day, long tokens) =>
        (long)await valkey.GetDatabase().ScriptEvaluateAsync(AddAndKeep, [KeyOf(trader, day)], [tokens, (long)Kept.TotalSeconds]);
}
