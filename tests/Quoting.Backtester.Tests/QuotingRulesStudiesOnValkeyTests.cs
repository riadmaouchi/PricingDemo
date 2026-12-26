using NSubstitute;
using Quoting.Adapters.Studies;
using Quoting.Entities;
using Quoting.UseCases;
using StackExchange.Redis;

namespace Quoting.Backtester.Tests;

public sealed class QuotingRulesStudiesOnValkeyTests
{
    private static readonly Guid StudyId = new("0193f000-0000-7000-8000-000000000001");
    private static readonly DateOnly Monday = new(2026, 12, 21);

    private static readonly QuotingRulesStudy Study = new(StudyId, "ada", new DateTimeOffset(2026, 12, 25, 9, 0, 0, TimeSpan.Zero), "BTC", Monday, Monday.AddDays(1), TimeSpan.FromMilliseconds(250),
        new ClientTiers(new Dictionary<string, string> { ["client"] = "Gold" }), [new AutoPricingRules([new AutoPricingRule("BTC", 1.5m, 2, -1, ClientTier: "Gold", MinimumAbsoluteDelta: 0.1)])]);

    private readonly IDatabase database = Substitute.For<IDatabase>();
    private readonly ValkeyQuotingRulesStudies studies;

    public QuotingRulesStudiesOnValkeyTests()
    {
        var valkey = Substitute.For<IConnectionMultiplexer>();
        valkey.GetDatabase(Arg.Any<int>(), Arg.Any<object?>()).Returns(database);
        studies = new ValkeyQuotingRulesStudies(valkey);
    }

    private object?[] SingleCallOf(string method) => database.ReceivedCalls().Single(call => call.GetMethodInfo().Name == method).GetArguments();

    private void Holds(string studyId, RedisValue kept) => database.StringGetAsync((RedisKey)$"desk:quoting-studies:{studyId}", Arg.Any<CommandFlags>()).Returns(kept);

    [Fact]
    public async Task A_study_is_kept_thirty_days_listed_as_unfinished_and_among_the_ten_latest_of_its_trader()
    {
        await studies.KeepAsync(Study);

        var write = SingleCallOf(nameof(IDatabase.StringSetAsync));
        (((RedisKey)write[0]!).ToString(), write[2]?.ToString()).ShouldBe(($"desk:quoting-studies:{StudyId:N}", "EX 2592000"));
        await database.Received(1).SetAddAsync("desk:quoting-studies:unfinished", StudyId.ToString("N"), Arg.Any<CommandFlags>());
        await database.Received(1).ListTrimAsync("desk:quoting-studies:of:ada", 0, 9, Arg.Any<CommandFlags>());
        Holds(StudyId.ToString("N"), (RedisValue)write[1]!);
        var read = (await studies.FindAsync(StudyId)).ShouldNotBeNull();
        (read.Trader, read.ClientReaction, read.Tiers.TierOf("client")).ShouldBe(("ada", TimeSpan.FromMilliseconds(250), "Gold"));
        read.Days.ShouldBe([Monday, Monday.AddDays(1)]);
        read.Settings.ShouldHaveSingleItem().Rules.ShouldBe(Study.Settings[0].Rules);
    }

    [Fact]
    public async Task A_study_forgotten_by_the_store_leaves_the_unfinished_ones()
    {
        await studies.KeepAsync(Study);
        Holds(StudyId.ToString("N"), (RedisValue)SingleCallOf(nameof(IDatabase.StringSetAsync))[1]!);
        RedisValue forgotten = Guid.NewGuid().ToString("N");
        database.SetMembersAsync("desk:quoting-studies:unfinished", Arg.Any<CommandFlags>()).Returns([forgotten, StudyId.ToString("N")]);
        database.ListRangeAsync("desk:quoting-studies:of:ada", Arg.Any<long>(), Arg.Any<long>(), Arg.Any<CommandFlags>()).Returns([StudyId.ToString("N"), forgotten]);

        (await studies.UnfinishedAsync()).ShouldHaveSingleItem().Id.ShouldBe(StudyId);
        (await studies.LatestOfAsync("ada")).ShouldHaveSingleItem().Id.ShouldBe(StudyId);
        (await studies.LatestOfAsync("grace")).ShouldBeEmpty();

        await database.Received(1).SetRemoveAsync("desk:quoting-studies:unfinished", forgotten, Arg.Any<CommandFlags>());
    }

    [Fact]
    public async Task Days_are_kept_one_by_one_and_read_back_in_order()
    {
        var replayed = new StudiedDay(Monday, 3, 1, 0, 0, [ReplayedRules.Nothing with { Requests = 2, Trades = 1, EdgeInDollars = 7.5m, MarkOutInDollarsByHorizon = new Dictionary<long, decimal> { [1_000] = 2m }, RiskRefusals = new Dictionary<RiskRefusal, int> { [RiskRefusal.VegaTooLarge] = 1 } }]);

        await studies.KeepDayAsync(StudyId, StudiedDay.Unanswered(Monday.AddDays(1)));
        await studies.KeepDayAsync(StudyId, replayed);

        var writes = database.ReceivedCalls().Where(call => call.GetMethodInfo().Name == nameof(IDatabase.HashSetAsync)).Select(call => call.GetArguments()).ToArray();
        writes.Select(write => write[1]!.ToString()).ShouldBe(["2026-12-22", "2026-12-21"]);
        database.HashValuesAsync(ValkeyQuotingRulesStudies.DaysKeyOf(StudyId), Arg.Any<CommandFlags>()).Returns([.. writes.Select(write => (RedisValue)write[2]!)]);
        var days = await studies.DaysOfAsync(StudyId);
        days.Select(day => (day.Day, day.IsUnanswered)).ShouldBe([(Monday, false), (Monday.AddDays(1), true)]);
        var rules = days[0].Settings.ShouldHaveSingleItem();
        (rules.HitRatio, rules.EdgeInDollars, rules.MarkOutInDollarsByHorizon[1_000], rules.RiskRefusals[RiskRefusal.VegaTooLarge]).ShouldBe((0.5m, 7.5m, 2m, 1));
        await database.Received(2).KeyExpireAsync(ValkeyQuotingRulesStudies.DaysKeyOf(StudyId), ValkeyQuotingRulesStudies.Retention, Arg.Any<ExpireWhen>(), Arg.Any<CommandFlags>());
    }

    [Fact]
    public async Task One_replica_holds_a_day_and_frees_only_its_own_claim()
    {
        var key = ValkeyQuotingRulesStudies.ClaimKeyOf(StudyId, Monday);
        database.LockTakeAsync(key, Arg.Any<RedisValue>(), TimeSpan.FromMinutes(20), Arg.Any<CommandFlags>()).Returns(true, false);

        var held = await studies.TryClaimAsync(StudyId, Monday, TimeSpan.FromMinutes(20));
        (await studies.TryClaimAsync(StudyId, Monday, TimeSpan.FromMinutes(20))).ShouldBeNull();
        await held.ShouldNotBeNull().DisposeAsync();

        var claimants = database.ReceivedCalls().Where(call => call.GetMethodInfo().Name == nameof(IDatabase.LockTakeAsync)).Select(call => (RedisValue)call.GetArguments()[1]!).ToArray();
        claimants.Distinct().Count().ShouldBe(2);
        await database.Received(1).LockReleaseAsync(key, claimants[0], Arg.Any<CommandFlags>());
    }

    [Fact]
    public async Task Attempts_are_counted_per_day_and_a_finished_study_is_no_longer_worked()
    {
        database.HashIncrementAsync(ValkeyQuotingRulesStudies.AttemptsKeyOf(StudyId), "2026-12-21", 1, Arg.Any<CommandFlags>()).Returns(3);

        (await studies.CountAttemptAsync(StudyId, Monday)).ShouldBe(3);
        await studies.FinishAsync(StudyId);

        await database.Received(1).SetRemoveAsync("desk:quoting-studies:unfinished", StudyId.ToString("N"), Arg.Any<CommandFlags>());
    }
}
