using System.Globalization;
using StackExchange.Redis;

namespace Gateway.RequestLimits;

public interface ISharedTokenBuckets
{
    Task<bool?> TryTakeAsync(string partition, int perSecond, int burst);
}

public sealed class ValkeySharedTokenBuckets(IConnectionMultiplexer valkey, TimeProvider timeProvider) : ISharedTokenBuckets
{
    private const string TakeOneToken = """
        local now = tonumber(ARGV[3])
        local rate = tonumber(ARGV[1])
        local burst = tonumber(ARGV[2])
        local held = redis.call('HMGET', KEYS[1], 'tokens', 'at')
        local tokens = tonumber(held[1]) or burst
        local at = tonumber(held[2]) or now
        tokens = math.min(burst, tokens + math.max(0, now - at) * rate / 1000)
        local taken = 0
        if tokens >= 1 then
          tokens = tokens - 1
          taken = 1
        end
        redis.call('HSET', KEYS[1], 'tokens', tostring(tokens), 'at', tostring(now))
        redis.call('PEXPIRE', KEYS[1], math.ceil(burst * 1000 / rate) + 1000)
        return taken
        """;

    public static RedisKey KeyOf(string partition) => $"desk:request-limits:{partition}";

    public async Task<bool?> TryTakeAsync(string partition, int perSecond, int burst)
    {
        try
        {
            var taken = await valkey.GetDatabase().ScriptEvaluateAsync(
                TakeOneToken,
                [KeyOf(partition)],
                [perSecond, burst, timeProvider.GetUtcNow().ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture)]);
            return (long)taken == 1;
        }
        catch (Exception exception) when (exception is RedisException or TimeoutException or ObjectDisposedException)
        {
            return null;
        }
    }
}

public static class SharedDeskRequestLimits
{
    public static IApplicationBuilder UseSharedDeskRequestLimits(this IApplicationBuilder app) =>
        app.Use(async (context, next) =>
        {
            var partition = DeskRequestLimits.PartitionKeyOf(context);
            if (partition != DeskRequestLimits.ExemptKey)
            {
                var limits = context.RequestServices.GetRequiredService<DeskRequestLimitsOptions>();
                var buckets = context.RequestServices.GetRequiredService<ISharedTokenBuckets>();
                if (await buckets.TryTakeAsync(partition, limits.RequestsPerSecond, limits.RequestBurst) == false)
                {
                    context.Response.StatusCode = StatusCodes.Status429TooManyRequests;
                    context.Response.Headers.RetryAfter = "1";
                    return;
                }
            }

            await next(context);
        });
}
