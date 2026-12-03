using Pricing.Contracts;
using Pricing.Entities;

namespace Pricing.Grains.Tests;

[Collection(PricingClusterCollection.Name)]
public sealed class DeskVolatilityMarksGrainTests(PricingClusterFixture fixture)
{
    [Fact]
    public async Task A_trader_changes_the_marks_of_an_expiry_with_the_version_read_and_every_revision_is_kept()
    {
        var marks = fixture.Cluster.GrainFactory.GetGrain<IDeskVolatilityMarksGrain>("MARKSHISTORY");
        var expiry = new DateOnly(2027, 3, 26);

        var first = await marks.ChangeAsync(expiry, 2, -1, 0, "alice");
        var stale = await marks.ChangeAsync(expiry, 3, 0, 0, "bob");
        var outOfRange = await marks.ChangeAsync(expiry, 31, 0, 1, "bob");
        var second = await marks.ChangeAsync(expiry, 0, 0, 1, "bob");

        first.IsAccepted.ShouldBeTrue();
        (stale.IsAccepted, stale.Rejection).ShouldBe((false, IDeskVolatilityMarksGrain.VersionConflict));
        (outOfRange.IsAccepted, outOfRange.Rejection).ShouldBe((false, IDeskVolatilityMarksGrain.OutOfRange));
        second.View.Revisions.Select(revision => (revision.Version, revision.ChangedBy)).ShouldBe([(2L, "bob"), (1L, "alice")]);
        (await marks.DescribeAsync(expiry)).ShouldBe(second.View, new DeskMarksViewComparer());
        (await marks.DescribeAsync(expiry.AddDays(7))).ShouldBe(new DeskVolatilityMarksView(expiry.AddDays(7), 0, 0, 0, []), new DeskMarksViewComparer());
    }

    [Fact]
    public async Task The_desk_fair_of_a_watched_chain_moves_with_the_marks()
    {
        var expiry = DateOnly.FromDateTime(TimeProvider.System.GetUtcNow().UtcDateTime).AddDays(40);
        ListedChainsForTests.Shared.List(new OptionChain(
            new OptionChainKey("MARKSFAIR", expiry),
            [new ListedOption(Guid.NewGuid(), OptionRight.Call, 60_000), new ListedOption(Guid.NewGuid(), OptionRight.Put, 60_000)],
            OptionChain.DefaultExpiryCutoff));
        ListedChainsForTests.Shared.Define("MARKSFAIR", new UnderlyingPricingParameters(0.5, 0.04, 0, Version: 1));
        var chain = fixture.Cluster.GrainFactory.GetGrain<IOptionChainGrain>(OptionChainGrainKey.For("MARKSFAIR", expiry));
        using var watching = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        await using var watcher = chain.WatchTheoreticalValuesAsync(watching.Token).GetAsyncEnumerator(watching.Token);
        await chain.QuoteSpotAsync(60_000, TimeProvider.System.GetUtcNow());
        await watcher.MoveNextAsync();
        watcher.Current.Values.DeskFairValues.ShouldNotBeNull().ShouldBe(watcher.Current.Values.TheoreticalValues);

        await fixture.Cluster.GrainFactory.GetGrain<IDeskVolatilityMarksGrain>("MARKSFAIR").ChangeAsync(expiry, 3, 0, 0, "alice");
        await chain.QuoteSpotAsync(60_000, TimeProvider.System.GetUtcNow());
        while (await watcher.MoveNextAsync() && watcher.Current.DeskMarksVersion == 0)
        {
        }

        (watcher.Current.DeskAtTheMoneyShift, watcher.Current.DeskMarksVersion).ShouldBe((3.0, 1L));
        watcher.Current.Values.DeskFairValues![0].ShouldBeGreaterThan(watcher.Current.Values.TheoreticalValues[0]);
        watcher.Current.Values.LineAt(0).DeskVolatility.ShouldBe(watcher.Current.Values.ModelVolatilities[0] + 0.03, 1e-12);
    }

    private sealed class DeskMarksViewComparer : IEqualityComparer<DeskVolatilityMarksView>
    {
        public bool Equals(DeskVolatilityMarksView? left, DeskVolatilityMarksView? right) =>
            left is not null && right is not null
            && left with { Revisions = [] } == right with { Revisions = [] }
            && left.Revisions.SequenceEqual(right.Revisions);

        public int GetHashCode(DeskVolatilityMarksView view) => view.ExpiryDate.GetHashCode();
    }
}
