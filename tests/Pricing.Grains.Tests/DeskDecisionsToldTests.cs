using Pricing.Contracts;
using Quoting.Contracts;
using RequestHistory.Contracts;

namespace Pricing.Grains.Tests;

[Collection(PricingClusterCollection.Name)]
public sealed class DeskDecisionsToldTests(PricingClusterFixture fixture)
{
    private const string DeskKey = IQuoteBlotterGrain.Desk;
    private readonly PublishedTradesForTests published = PublishedTradesForTests.Shared;

    private static DateOnly ExpiryIn(int days) => DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime).AddDays(days);

    private static Task RestartAsync(IAddressable grain) =>
        grain.Cast<Orleans.Core.Internal.IGrainManagementExtension>().DeactivateOnIdle(TestContext.Current.CancellationToken).AsTask();

    private async Task RefusedAgainAsync(string key)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        var refusedBefore = published.DecisionsRefusedFor(key);
        while (published.DecisionsRefusedFor(key) == refusedBefore)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(20), timeout.Token);
        }
    }

    [Fact]
    public async Task A_change_of_the_desk_marks_is_told_with_what_it_replaces_until_the_marks_go_back_to_the_market()
    {
        const string underlying = "MARKSTOLD";
        var marks = fixture.Cluster.GrainFactory.GetGrain<IDeskVolatilityMarksGrain>(underlying);
        var expiry = ExpiryIn(71);
        var changed = await marks.ChangeAsync(expiry, 4, -1.5, 0, "alice", "fed tonight");
        (await marks.ChangeAsync(expiry, 31, 0, 1, "bob")).IsAccepted.ShouldBeFalse();

        var told = await published.DecisionsOnceToldAsync(underlying, _ => true, 2);

        told.Count.ShouldBe(2);
        told[0].ShouldBe(new DeskDecisionTaken(told[0].DecisionId, changed.View.Revisions[0].ChangedAt, "alice", "DeskMarksChanged", underlying, expiry, "at the money 0; skew 0", "at the money 4; skew -1.5", "fed tonight"));
        (told[1].DecidedBy, told[1].Before, told[1].After).ShouldBe((IDeskVolatilityMarksGrain.ExpiredBy, "at the money 4; skew -1.5", "at the money 0; skew 0"));
        told[1].DecisionId.ShouldNotBe(told[0].DecisionId);
    }

    [Fact]
    public async Task Marks_changed_while_the_broker_is_down_are_told_once_in_order_even_after_a_restart()
    {
        const string underlying = "MARKSTOLDLATER";
        var marks = fixture.Cluster.GrainFactory.GetGrain<IDeskVolatilityMarksGrain>(underlying);
        var expiry = ExpiryIn(72);
        published.MakeTheDecisionLogUnreachableFor(underlying);
        (await marks.ChangeAsync(expiry, 1, 0, 0, "alice")).IsAccepted.ShouldBeTrue();
        (await marks.ChangeAsync(expiry, 0, 0, 1, "bob")).IsAccepted.ShouldBeTrue();
        await RefusedAgainAsync(underlying);

        await RestartAsync(marks);
        await marks.DescribeAsync(expiry);
        await RefusedAgainAsync(underlying);
        published.MakeTheDecisionLogReachableFor(underlying);

        (await published.DecisionsOnceToldAsync(underlying, _ => true, 2)).Select(decision => decision.DecidedBy).ShouldBe(["alice", "bob"]);
        await RestartAsync(marks);
        (await marks.ChangeAsync(expiry, 1, 0, 2, "carol")).IsAccepted.ShouldBeTrue();
        (await published.DecisionsOnceToldAsync(underlying, _ => true, 3)).Take(3).Select(decision => decision.DecidedBy).ShouldBe(["alice", "bob", "carol"]);
    }

    [Fact]
    public async Task A_halt_of_the_desk_and_its_end_are_told_once_even_when_the_desk_restarts_while_the_broker_is_down()
    {
        var reason = $"venue outage {Guid.NewGuid():N}";
        var desk = fixture.Cluster.GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk);
        published.MakeTheDecisionLogUnreachableFor(DeskKey);
        try
        {
            await desk.HaltQuotingAsync($" {reason} ", "alice");
            await desk.HaltQuotingAsync("a second halt changes nothing", "bob");
            await RefusedAgainAsync(DeskKey);
            await RestartAsync(desk);
            await desk.DescribeDeskAsync();
            await RefusedAgainAsync(DeskKey);
        }
        finally
        {
            await desk.ResumeQuotingAsync("bob");
            await desk.ResumeQuotingAsync("carol");
            published.MakeTheDecisionLogReachableFor(DeskKey);
        }

        var told = await published.DecisionsOnceToldAsync(DeskKey, decision => decision.Reason == reason, 2);

        told.Select(decision => (decision.Kind, decision.DecidedBy, decision.Before, decision.After, decision.UnderlyingSymbol, decision.ExpiryDate)).ShouldBe(
        [
            ("DeskHalted", "alice", "quoting", "halted", null, null),
            ("DeskResumed", "bob", "halted", "quoting", null, null),
        ]);
        var lifted = (await desk.DescribeDeskAsync()).LiftedHalts.ShouldNotBeNull().Single(halt => halt.Reason == reason);
        told.Select(decision => decision.DecidedAt).ShouldBe([lifted.HaltedAt, lifted.LiftedAt]);
        published.DecisionsOf(DeskKey).ShouldNotContain(decision => decision.Reason == "a second halt changes nothing");
    }
}
