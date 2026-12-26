using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using Quoting.Adapters;
using Quoting.Entities;
using Quoting.UseCases;

namespace Quoting.Backtester.Tests;

public sealed class StudyQuotingRulesTests
{
    private static readonly DateOnly Monday = new(2026, 12, 21);
    private static readonly DateOnly Tuesday = Monday.AddDays(1);
    private static readonly DateTimeOffset Midnight = new(2026, 12, 21, 0, 0, 0, TimeSpan.Zero);
    private static readonly DateOnly FirstExpiry = new(2027, 1, 1);

    private static readonly QuotedOption Unvalued = new(new Guid(99, 0, 0, new byte[8]), "BTC", FirstExpiry, 90_000, QuotedRight.Call);

    private readonly StudiesInMemory studies = new();
    private readonly List<RecordedRequest> archive = [];
    private readonly IRecordedRequests recorded = Substitute.For<IRecordedRequests>();
    private readonly IRecordedValuations valuations = Substitute.For<IRecordedValuations>();
    private readonly FakeTimeProvider clock = new(Midnight.AddDays(4));

    private bool answers = true;

    public StudyQuotingRulesTests()
    {
        recorded.SettledBetweenAsync("BTC", Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(call => answers ? [.. archive.Where(request => request.RequestedAt >= call.ArgAt<DateTimeOffset>(1) && request.RequestedAt < call.ArgAt<DateTimeOffset>(2))] : null);
        valuations.OfOptionsAsync("BTC", Arg.Any<DateOnly>(), Arg.Any<IReadOnlySet<Guid>>(), Arg.Any<ReplayedPeriod>(), Arg.Any<CancellationToken>())
            .Returns(call => call.ArgAt<IReadOnlySet<Guid>>(2).Where(option => option != Unvalued.OptionId).ToDictionary(option => option, _ => Flat(call.ArgAt<ReplayedPeriod>(3))));
    }

    private static IReadOnlyList<PricedInstant> Flat(ReplayedPeriod period) =>
        [.. Enumerable.Range(0, (int)period.Duration.TotalSeconds).Select(second => period.From.AddSeconds(second)).Select(at => new PricedInstant(at,
            new OptionPricingInputs(1_000, 5m, ScreenMarket.None, new PricingConditions(0.5, 40, 60_000, 60_000, 1, "Smile", null, ValuedAt: at, Delta: 0.5))))];

    private void Trade(DateTimeOffset at, int expiries = 1, decimal price = 1_005m)
    {
        for (var expiry = 0; expiry < expiries; expiry++)
        {
            var option = new QuotedOption(new Guid(expiry + 1, 0, 0, new byte[8]), "BTC", FirstExpiry.AddDays(expiry), 60_000, QuotedRight.Call);
            archive.Add(new RecordedRequest(Guid.NewGuid(), "client", QuotedStrategy.OfOneOption(option), 1m, at, new RecordedTrade(ClientSide.Buy, price)));
        }
    }

    private static QuotingRulesStudy Study(DateOnly last, params int[] halfSpreads) =>
        new(new Guid(7, 7, 7, new byte[8]), "ada", Midnight.AddDays(4), "BTC", Monday, last, TimeSpan.Zero, ClientTiers.None,
            [.. halfSpreads.Select(halfSpread => new AutoPricingRules([new AutoPricingRule(null, 0m, halfSpread, 0)]))]);

    private Task<int> AdvanceAsync() =>
        new StudyQuotingRules(studies, new CompareQuotingRules(recorded, valuations, new LiveQuotingOptions().ToLiveQuoting()), clock).AdvanceAsync(TestContext.Current.CancellationToken);

    private async Task<IReadOnlyList<RecordedRequest>?> HeldPastTheClaimAsync(CancellationToken cancellationToken)
    {
        clock.Advance(StudyQuotingRules.LongestDay);
        await Task.Delay(Timeout.InfiniteTimeSpan, clock, cancellationToken);
        return [];
    }

    [Fact]
    public async Task Each_day_is_replayed_once_and_the_study_is_finished_when_all_are()
    {
        Trade(Midnight.AddHours(9));
        Trade(Midnight.AddHours(33));
        Trade(Midnight.AddHours(34), price: 1_010m);
        var study = Study(Tuesday, 1, 2);
        await studies.KeepAsync(study);

        (await AdvanceAsync()).ShouldBe(2);
        (await AdvanceAsync()).ShouldBe(0);

        var days = await studies.DaysOfAsync(study.Id);
        days.Select(day => (day.Day, day.RecordedRequests, day.PartsTooBusyToReplay, day.IsUnanswered)).ShouldBe([(Monday, 1, 0, false), (Tuesday, 2, 0, false)]);
        days[1].Settings.Select(rules => (rules.Requests, rules.Trades, rules.EdgeInDollars)).ShouldBe([(2, 2, 10m), (2, 1, 10m)]);
        (await studies.UnfinishedAsync()).ShouldBeEmpty();
        studies.Claimed.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_day_too_busy_for_one_replay_is_cut_and_its_parts_are_added()
    {
        foreach (var hour in Enumerable.Range(0, 24))
        {
            Trade(Midnight.AddHours(hour).AddMinutes(5), expiries: 4);
        }

        var study = Study(Monday, 1);
        await studies.KeepAsync(study);

        await AdvanceAsync();

        var day = (await studies.DaysOfAsync(study.Id)).ShouldHaveSingleItem();
        (day.RecordedRequests, day.PartsTooBusyToReplay, day.WithoutAMarket).ShouldBe((96, 0, 0));
        var rules = day.Settings.ShouldHaveSingleItem();
        (rules.Requests, rules.Trades, rules.EdgeInDollars, rules.MarkOutInDollarsByHorizon[60_000]).ShouldBe((96, 96, 480m, 480m));
    }

    [Fact]
    public async Task A_part_still_too_busy_at_its_shortest_is_told_and_the_rest_of_the_day_is_kept()
    {
        Trade(Midnight.AddMinutes(1), expiries: 45);
        Trade(Midnight.AddHours(20));
        var study = Study(Monday, 1, 2);
        await studies.KeepAsync(study);

        await AdvanceAsync();

        var day = (await studies.DaysOfAsync(study.Id)).ShouldHaveSingleItem();
        (day.RecordedRequests, day.PartsTooBusyToReplay).ShouldBe((46, 1));
        day.Settings.Select(rules => rules.Requests).ShouldBe([1, 1]);
    }

    [Fact]
    public async Task What_each_part_of_a_cut_day_could_not_replay_is_added()
    {
        foreach (var start in new[] { Midnight.AddMinutes(1), Midnight.AddHours(12).AddMinutes(1) })
        {
            Trade(start, expiries: 45);
            archive.Add(archive[^1] with { RequestId = Guid.NewGuid(), RequestedAt = start.AddHours(3), Trade = null });
            archive.Add(archive[0] with { RequestId = Guid.NewGuid(), RequestedAt = start.AddHours(4), Strategy = QuotedStrategy.OfOneOption(Unvalued) });
        }

        var study = Study(Monday, 1);
        await studies.KeepAsync(study);

        await AdvanceAsync();

        var day = (await studies.DaysOfAsync(study.Id)).ShouldHaveSingleItem();
        (day.RecordedRequests, day.PartsTooBusyToReplay, day.WithoutATrade, day.WithoutAMarket).ShouldBe((94, 2, 2, 2));
    }

    [Fact]
    public async Task A_day_another_replica_holds_is_left_to_it()
    {
        var study = Study(Tuesday, 1);
        await studies.KeepAsync(study);
        studies.Claimed.Add((study.Id, Monday));

        (await AdvanceAsync()).ShouldBe(1);

        (await studies.DaysOfAsync(study.Id)).ShouldHaveSingleItem().Day.ShouldBe(Tuesday);
        (await studies.UnfinishedAsync()).ShouldHaveSingleItem();
    }

    [Fact]
    public async Task An_outage_is_tried_again_five_times_then_the_day_is_told_unanswered()
    {
        answers = false;
        var study = Study(Monday, 1);
        await studies.KeepAsync(study);

        for (var attempt = 0; attempt < StudyQuotingRules.MostAttempts; attempt++)
        {
            (await AdvanceAsync()).ShouldBe(0);
        }

        (await studies.UnfinishedAsync()).ShouldHaveSingleItem();
        (await AdvanceAsync()).ShouldBe(1);
        (await studies.DaysOfAsync(study.Id)).ShouldHaveSingleItem().IsUnanswered.ShouldBeTrue();
        (await studies.UnfinishedAsync()).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_replay_outliving_its_claim_is_given_up_and_the_claim_released()
    {
        recorded.SettledBetweenAsync("BTC", Arg.Any<DateTimeOffset>(), Arg.Any<DateTimeOffset>(), Arg.Any<CancellationToken>())
            .Returns(call => HeldPastTheClaimAsync(call.ArgAt<CancellationToken>(3)));
        var study = Study(Monday, 1);
        await studies.KeepAsync(study);

        (await AdvanceAsync()).ShouldBe(0);

        studies.Claimed.ShouldBeEmpty();
        (await studies.UnfinishedAsync()).ShouldHaveSingleItem();
    }

    [Fact]
    public void Two_parts_of_a_day_add_what_they_did_and_keep_the_larger_peaks()
    {
        ReplayedRules morning = new(2, 1, 1, 0, 10m, new Dictionary<long, decimal> { [1_000] = 1m }, 500m, 20m, new Dictionary<RiskRefusal, int> { [RiskRefusal.NetDeltaTooLarge] = 1 });
        ReplayedRules evening = new(3, 2, 2, 1, -4m, new Dictionary<long, decimal> { [1_000] = 2m, [10_000] = 5m }, 300m, 30m, new Dictionary<RiskRefusal, int> { [RiskRefusal.NetDeltaTooLarge] = 2 });

        var day = morning.Plus(evening);

        (day.Requests, day.Trades, day.RefusedHits, day.PartialFills, day.EdgeInDollars, day.PeakDollarDelta, day.PeakVegaPerVolatilityPoint, day.HitRatio).ShouldBe((5, 3, 3, 1, 6m, 500m, 30m, 0.6m));
        day.MarkOutInDollarsByHorizon.ShouldBe(new Dictionary<long, decimal> { [1_000] = 3m, [10_000] = 5m }, ignoreOrder: true);
        day.RiskRefusals.ShouldBe(new Dictionary<RiskRefusal, int> { [RiskRefusal.NetDeltaTooLarge] = 3 });
        ReplayedRules.Nothing.HitRatio.ShouldBeNull();
    }
}
