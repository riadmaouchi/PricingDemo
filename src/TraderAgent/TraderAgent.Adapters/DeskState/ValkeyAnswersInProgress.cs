using StackExchange.Redis;
using TraderAgent.UseCases;

namespace TraderAgent.Adapters.DeskState;

public sealed class ValkeyAnswersInProgress(IConnectionMultiplexer valkey) : IAnswersInProgress
{
    public static RedisKey KeyOf(string trader) => $"desk:agent:answering:{trader}";

    public async Task<IAsyncDisposable?> TryStartAsync(string trader, TimeSpan longest)
    {
        var database = valkey.GetDatabase();
        RedisValue answer = Guid.NewGuid().ToString("N");
        return await database.LockTakeAsync(KeyOf(trader), answer, longest) ? new AnswerInProgress(database, KeyOf(trader), answer) : null;
    }

    private sealed class AnswerInProgress(IDatabase database, RedisKey key, RedisValue answer) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync() => await database.LockReleaseAsync(key, answer);
    }
}
