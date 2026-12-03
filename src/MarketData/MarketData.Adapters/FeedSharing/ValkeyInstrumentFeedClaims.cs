using System.Globalization;
using MarketData.Entities;
using MarketData.UseCases.FeedSharing;
using StackExchange.Redis;

namespace MarketData.Adapters.FeedSharing;

public sealed class ValkeyInstrumentFeedClaims(IConnectionMultiplexer valkey) : IInstrumentFeedClaims
{
    public const string KeyPrefix = "{market-data-feeds}:";
    private const int KeysPerRead = 1_000;
    private const string OfferedSuffix = ":offered";

    private const string Take = """
        local owner = redis.call('GET', KEYS[1])
        if not owner then
          redis.call('SET', KEYS[1], ARGV[1], 'PX', ARGV[2])
          return 1
        end
        local offeredBy = string.match(owner, '^(%d+):offered$')
        if offeredBy and offeredBy ~= ARGV[1] then
          redis.call('SET', KEYS[1], ARGV[1], 'PX', ARGV[2])
          return 1
        end
        return 0
        """;

    private const string Offer = """
        if redis.call('GET', KEYS[1]) == ARGV[1] then
          redis.call('SET', KEYS[1], ARGV[1] .. ':offered', 'KEEPTTL')
          return 1
        end
        return 0
        """;

    private const string Renew = """
        local renewed = 0
        for index, key in ipairs(KEYS) do
          local owner = redis.call('GET', key)
          if owner == ARGV[1] or owner == ARGV[1] .. ':offered' then
            redis.call('PEXPIRE', key, ARGV[2])
            renewed = renewed + 1
          end
        end
        return renewed
        """;

    public static RedisKey KeyOf(InstrumentFeed feed) => $"{KeyPrefix}{feed.Key}";

    public async Task<IReadOnlyDictionary<InstrumentFeed, FeedClaim>> ReadAsync(IReadOnlyList<InstrumentFeed> feeds, CancellationToken cancellationToken)
    {
        var database = valkey.GetDatabase();
        var claims = new Dictionary<InstrumentFeed, FeedClaim>();
        foreach (var chunk in feeds.Chunk(KeysPerRead))
        {
            var owners = await database.StringGetAsync([.. chunk.Select(KeyOf)]);
            for (var index = 0; index < chunk.Length; index++)
            {
                if (ClaimOf(owners[index]) is { } claim)
                {
                    claims[chunk[index]] = claim;
                }
            }
        }

        return claims;
    }

    public async Task<bool> TryTakeAsync(InstrumentFeed feed, FeederPair pair, TimeSpan lease, CancellationToken cancellationToken) =>
        (int)await valkey.GetDatabase().ScriptEvaluateAsync(Take, [KeyOf(feed)], [PairText(pair), (long)lease.TotalMilliseconds]) == 1;

    public async Task RenewAsync(IReadOnlyCollection<InstrumentFeed> feeds, FeederPair pair, TimeSpan lease, CancellationToken cancellationToken)
    {
        var database = valkey.GetDatabase();
        foreach (var chunk in feeds.Chunk(KeysPerRead))
        {
            await database.ScriptEvaluateAsync(Renew, [.. chunk.Select(KeyOf)], [PairText(pair), (long)lease.TotalMilliseconds]);
        }
    }

    public async Task<bool> OfferAsync(InstrumentFeed feed, FeederPair pair, CancellationToken cancellationToken) =>
        (int)await valkey.GetDatabase().ScriptEvaluateAsync(Offer, [KeyOf(feed)], [PairText(pair)]) == 1;

    private static string PairText(FeederPair pair) => pair.Number.ToString(CultureInfo.InvariantCulture);

    private static FeedClaim? ClaimOf(RedisValue owner)
    {
        if (owner.IsNullOrEmpty)
        {
            return null;
        }

        var text = owner.ToString();
        var isOffered = text.EndsWith(OfferedSuffix, StringComparison.Ordinal);
        var number = isOffered ? text[..^OfferedSuffix.Length] : text;
        return int.TryParse(number, NumberStyles.None, CultureInfo.InvariantCulture, out var pair) ? new FeedClaim(new FeederPair(pair), isOffered) : null;
    }
}
