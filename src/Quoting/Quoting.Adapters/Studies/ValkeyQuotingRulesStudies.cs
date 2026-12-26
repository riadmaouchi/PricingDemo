using System.Globalization;
using System.Text.Json;
using Quoting.UseCases;
using StackExchange.Redis;

namespace Quoting.Adapters.Studies;

public sealed class ValkeyQuotingRulesStudies(IConnectionMultiplexer valkey) : IQuotingRulesStudies
{
    public static readonly RedisKey UnfinishedStudies = "desk:quoting-studies:unfinished";
    public const int KeptPerTrader = 10;

    public static readonly TimeSpan Retention = TimeSpan.FromDays(30);

    private IDatabase Database => valkey.GetDatabase();

    public static RedisKey KeyOf(Guid studyId) => $"desk:quoting-studies:{studyId:N}";

    public static RedisKey TraderKeyOf(string trader) => $"desk:quoting-studies:of:{trader}";

    public static RedisKey DaysKeyOf(Guid studyId) => $"desk:quoting-studies:{studyId:N}:days";

    public static RedisKey AttemptsKeyOf(Guid studyId) => $"desk:quoting-studies:{studyId:N}:attempts";

    public static RedisKey ClaimKeyOf(Guid studyId, DateOnly day) => $"desk:quoting-studies:{studyId:N}:claims:{FieldOf(day)}";

    public async Task KeepAsync(QuotingRulesStudy study)
    {
        await Database.StringSetAsync(KeyOf(study.Id), JsonSerializer.Serialize(study), Retention);
        await Database.SetAddAsync(UnfinishedStudies, study.Id.ToString("N"));
        await Database.ListLeftPushAsync(TraderKeyOf(study.Trader), study.Id.ToString("N"));
        await Database.ListTrimAsync(TraderKeyOf(study.Trader), 0, KeptPerTrader - 1);
        await Database.KeyExpireAsync(TraderKeyOf(study.Trader), Retention);
    }

    public async Task<QuotingRulesStudy?> FindAsync(Guid studyId) =>
        await Database.StringGetAsync(KeyOf(studyId)) is { HasValue: true } kept ? JsonSerializer.Deserialize<QuotingRulesStudy>(kept.ToString()) : null;

    public async Task<IReadOnlyList<QuotingRulesStudy>> LatestOfAsync(string trader)
    {
        var studies = new List<QuotingRulesStudy>();
        foreach (var studyId in await Database.ListRangeAsync(TraderKeyOf(trader)))
        {
            if (await FindAsync(Guid.ParseExact(studyId.ToString(), "N")) is { } study)
            {
                studies.Add(study);
            }
        }

        return studies;
    }

    public async Task<IReadOnlyList<QuotingRulesStudy>> UnfinishedAsync()
    {
        var studies = new List<QuotingRulesStudy>();
        foreach (var studyId in await Database.SetMembersAsync(UnfinishedStudies))
        {
            if (await FindAsync(Guid.ParseExact(studyId.ToString(), "N")) is { } study)
            {
                studies.Add(study);
            }
            else
            {
                await Database.SetRemoveAsync(UnfinishedStudies, studyId);
            }
        }

        return [.. studies.OrderBy(study => study.AskedAt)];
    }

    public async Task<IReadOnlyList<StudiedDay>> DaysOfAsync(Guid studyId) =>
        [.. (await Database.HashValuesAsync(DaysKeyOf(studyId))).Select(day => JsonSerializer.Deserialize<StudiedDay>(day.ToString())!).OrderBy(day => day.Day)];

    public async Task<IAsyncDisposable?> TryClaimAsync(Guid studyId, DateOnly day, TimeSpan longest)
    {
        RedisValue claimant = Guid.NewGuid().ToString("N");
        return await Database.LockTakeAsync(ClaimKeyOf(studyId, day), claimant, longest) ? new Claim(Database, ClaimKeyOf(studyId, day), claimant) : null;
    }

    public async Task<long> CountAttemptAsync(Guid studyId, DateOnly day)
    {
        var attempts = await Database.HashIncrementAsync(AttemptsKeyOf(studyId), FieldOf(day));
        await Database.KeyExpireAsync(AttemptsKeyOf(studyId), Retention);
        return attempts;
    }

    public async Task KeepDayAsync(Guid studyId, StudiedDay day)
    {
        await Database.HashSetAsync(DaysKeyOf(studyId), FieldOf(day.Day), JsonSerializer.Serialize(day));
        await Database.KeyExpireAsync(DaysKeyOf(studyId), Retention);
    }

    public Task FinishAsync(Guid studyId) => Database.SetRemoveAsync(UnfinishedStudies, studyId.ToString("N"));

    private static string FieldOf(DateOnly day) => day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    private sealed class Claim(IDatabase database, RedisKey key, RedisValue claimant) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync() => await database.LockReleaseAsync(key, claimant);
    }
}
