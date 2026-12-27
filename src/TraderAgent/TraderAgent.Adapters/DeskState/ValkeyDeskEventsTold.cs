using System.Globalization;
using StackExchange.Redis;
using TraderAgent.Adapters.Model;
using TraderAgent.Entities;
using TraderAgent.UseCases;

namespace TraderAgent.Adapters.DeskState;

public sealed class ValkeyDeskEventsTold(IConnectionMultiplexer valkey, int mostAnswersPerHour, TimeSpan pauseOnASubject, TraderAgentMetrics metrics, TimeProvider timeProvider) : IDeskEventsTold
{
    private const string TakeWithinTheHour = """
        local taken = {}
        if tonumber(redis.call('GET', KEYS[1]) or '0') >= tonumber(ARGV[1]) then
          return taken
        end
        for position = 2, #KEYS do
          if redis.call('SET', KEYS[position], 'told', 'NX', 'PX', ARGV[2]) then
            taken[#taken + 1] = position - 2
          end
        end
        if #taken > 0 then
          redis.call('INCR', KEYS[1])
          redis.call('EXPIRE', KEYS[1], 3600)
        end
        return taken
        """;

    private const string GiveBack = """
        if tonumber(redis.call('GET', KEYS[1]) or '0') > 0 then
          redis.call('DECR', KEYS[1])
        end
        for position = 2, #KEYS do
          redis.call('DEL', KEYS[position])
        end
        """;

    public async Task<IReadOnlyList<DeskEvent>> TakeAsync(string trader, IReadOnlyList<DeskEvent> events)
    {
        var positions = (int[]?)await valkey.GetDatabase().ScriptEvaluateAsync(TakeWithinTheHour, KeysOf(trader, events), [mostAnswersPerHour, (long)pauseOnASubject.TotalMilliseconds]);
        DeskEvent[] taken = [.. (positions ?? []).Select(position => events[position])];
        foreach (var happened in taken)
        {
            metrics.Count(happened);
        }

        return taken;
    }

    public Task GiveBackAsync(string trader, IReadOnlyList<DeskEvent> events) => valkey.GetDatabase().ScriptEvaluateAsync(GiveBack, KeysOf(trader, events));

    private RedisKey[] KeysOf(string trader, IReadOnlyList<DeskEvent> events) =>
    [
        string.Create(CultureInfo.InvariantCulture, $"desk:agent:event-answers:{trader}:{timeProvider.GetUtcNow().UtcDateTime:yyyy-MM-ddTHH}"),
        .. events.Select(happened => (RedisKey)$"desk:agent:event-told:{trader}:{happened.Key}"),
    ];
}
