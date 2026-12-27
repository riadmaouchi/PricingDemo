using System.Globalization;
using StackExchange.Redis;
using TraderAgent.Entities;
using TraderAgent.UseCases;

namespace TraderAgent.Adapters.DeskState;

public sealed class ValkeyTokenLedger(IConnectionMultiplexer valkey) : ITokenLedger, ITokenHistory
{
    private const string AddAndKeep = """
        local spent = redis.call('INCRBY', KEYS[1], ARGV[1])
        redis.call('EXPIRE', KEYS[1], ARGV[2])
        return spent
        """;

    public static readonly TimeSpan Kept = TimeSpan.FromDays(ReviewAssistant.MostDays + 1);

    public static RedisKey KeyOf(string trader, DateOnly day) =>
        string.Create(CultureInfo.InvariantCulture, $"desk:agent:tokens:{trader}:{day:yyyy-MM-dd}");

    public async Task<long> SpentAsync(string trader, DateOnly day) => (long)await valkey.GetDatabase().StringGetAsync(KeyOf(trader, day));

    public async Task<IReadOnlyList<DayOfTokens>> SpentOnAsync(string trader, IReadOnlyList<DateOnly> days)
    {
        var spent = await valkey.GetDatabase().StringGetAsync([.. days.Select(day => KeyOf(trader, day))]);
        return [.. days.Zip(spent, (day, tokens) => new DayOfTokens(day, (long)tokens))];
    }

    public async Task<long> SpendAsync(string trader, DateOnly day, long tokens) =>
        (long)await valkey.GetDatabase().ScriptEvaluateAsync(AddAndKeep, [KeyOf(trader, day)], [tokens, (long)Kept.TotalSeconds]);
}
