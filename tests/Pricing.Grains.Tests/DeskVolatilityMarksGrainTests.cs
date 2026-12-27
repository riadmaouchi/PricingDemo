using System.Collections.Concurrent;
using System.Diagnostics.Metrics;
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
        var expiry = DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime).AddDays(97);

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
    public async Task The_marks_held_are_listed_with_the_time_they_go_back_to_the_market_but_not_the_neutral_ones()
    {
        var marks = fixture.Cluster.GrainFactory.GetGrain<IDeskVolatilityMarksGrain>("MARKSHELD");
        var expiry = DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime).AddDays(98);
        (await marks.DescribeHeldAsync()).ShouldBeEmpty();
        await marks.ChangeAsync(expiry.AddDays(7), 1, 0, 0, "alice");
        var held = await marks.ChangeAsync(expiry, 2, -1, 0, "bob");
        await marks.ChangeAsync(expiry.AddDays(14), 1, 0, 0, "alice");
        await marks.ChangeAsync(expiry.AddDays(14), 0, 0, 1, "alice");

        var listed = await marks.DescribeHeldAsync();

        listed.Select(line => line.ExpiryDate).ShouldBe([expiry, expiry.AddDays(7)]);
        listed[0].ShouldBe(new HeldDeskMarks(expiry, 2, -1, 1, "bob", held.View.Revisions[0].ChangedAt + PricingSiloConfigurator.MarksLifetime));
    }

    [Fact]
    public async Task The_desk_fair_of_a_watched_chain_moves_with_the_marks()
    {
        var expiry = DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime).AddDays(40);
        ListedChainsForTests.Shared.List(new OptionChain(
            new OptionChainKey("MARKSFAIR", expiry),
            [new ListedOption(Guid.NewGuid(), OptionRight.Call, 60_000), new ListedOption(Guid.NewGuid(), OptionRight.Put, 60_000)],
            OptionChain.DefaultExpiryCutoff));
        ListedChainsForTests.Shared.Define("MARKSFAIR", new UnderlyingPricingParameters(0.5, 0.04, 0, Version: 1));
        var chain = fixture.Cluster.GrainFactory.GetGrain<IOptionChainGrain>(OptionChainGrainKey.For("MARKSFAIR", expiry));
        using var watching = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        await using var watcher = chain.WatchTheoreticalValuesAsync(watching.Token).GetAsyncEnumerator(watching.Token);
        await chain.QuoteSpotAsync(60_000, TestClock.Current.GetUtcNow());
        await watcher.MoveNextAsync();
        watcher.Current.Values.DeskFairValues.ShouldNotBeNull().ShouldBe(watcher.Current.Values.TheoreticalValues);

        await fixture.Cluster.GrainFactory.GetGrain<IDeskVolatilityMarksGrain>("MARKSFAIR").ChangeAsync(expiry, 3, 0, 0, "alice", "earnings next week");
        await chain.QuoteSpotAsync(60_000, TestClock.Current.GetUtcNow());
        while (await watcher.MoveNextAsync() && watcher.Current.DeskMarksVersion == 0)
        {
        }

        (watcher.Current.DeskAtTheMoneyShift, watcher.Current.DeskMarksVersion).ShouldBe((3.0, 1L));
        watcher.Current.Values.DeskFairValues![0].ShouldBeGreaterThan(watcher.Current.Values.TheoreticalValues[0]);
        watcher.Current.Values.LineAt(0).DeskVolatility.ShouldBe(watcher.Current.Values.ModelVolatilities[0] + 0.03, 1e-12);
    }

    [Fact]
    public async Task A_large_change_needs_a_reason_kept_with_its_revision_and_a_change_beyond_ten_points_is_refused()
    {
        var marks = fixture.Cluster.GrainFactory.GetGrain<IDeskVolatilityMarksGrain>("MARKSGUARDS");
        var expiry = DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime).AddDays(188);

        var withoutReason = await marks.ChangeAsync(expiry, 4, 0, 0, "alice");
        var withReason = await marks.ChangeAsync(expiry, 4, 0, 0, "alice", "  vol event after the fed  ");
        var tooLarge = await marks.ChangeAsync(expiry, 15, 0, 1, "alice", "squeeze");
        var backToTheMarket = await marks.ChangeAsync(expiry, 0, 0, 1, "bob");

        (withoutReason.IsAccepted, withoutReason.Rejection).ShouldBe((false, "ReasonRequired"));
        withReason.IsAccepted.ShouldBeTrue();
        withReason.View.Revisions[0].Reason.ShouldBe("vol event after the fed");
        (tooLarge.IsAccepted, tooLarge.Rejection).ShouldBe((false, "ChangeTooLarge"));
        backToTheMarket.IsAccepted.ShouldBeTrue();
        backToTheMarket.View.Revisions[0].Reason.ShouldBeNull();
    }

    [Fact]
    public async Task Marks_go_back_to_the_market_at_the_end_of_their_lifetime_with_a_revision_saying_so()
    {
        var marks = fixture.Cluster.GrainFactory.GetGrain<IDeskVolatilityMarksGrain>("MARKSLIFETIME");
        var expiry = DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime).AddDays(279);
        (await marks.ChangeAsync(expiry, 1.5, -1, 0, "alice")).IsAccepted.ShouldBeTrue();

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(PricingSiloConfigurator.MarksLifetime * 3);
        var view = await marks.DescribeAsync(expiry);
        while (view.Version < 2)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(200), timeout.Token);
            view = await marks.DescribeAsync(expiry);
        }

        (view.AtTheMoneyShift, view.SkewShift).ShouldBe((0.0, 0.0));
        (view.Revisions[0].ChangedBy, view.Revisions[0].Reason).ShouldBe((IDeskVolatilityMarksGrain.ExpiredBy, DeskVolatilityMarksGrain.ExpiryReason));
        (view.Revisions[0].ChangedAt - view.Revisions[1].ChangedAt).ShouldBeGreaterThanOrEqualTo(PricingSiloConfigurator.MarksLifetime);
    }

    [Fact]
    public async Task An_expiry_keeps_its_twenty_latest_revisions()
    {
        var marks = fixture.Cluster.GrainFactory.GetGrain<IDeskVolatilityMarksGrain>("MARKSKEPT");
        var expiry = DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime).AddDays(55);

        DeskVolatilityMarksChange? last = null;
        for (var version = 0; version < DeskVolatilityMarksGrain.KeptRevisions + 2; version++)
        {
            last = await marks.ChangeAsync(expiry, version % 2 == 0 ? 1 : 0, 0, version, "alice");
        }

        var revisions = last.ShouldNotBeNull().View.Revisions;
        revisions.Length.ShouldBe(DeskVolatilityMarksGrain.KeptRevisions);
        (revisions[0].Version, revisions[^1].Version).ShouldBe((22L, 3L));
    }

    [Fact]
    public async Task Each_accepted_change_is_counted_as_small_or_large_and_marks_reaching_their_lifetime_as_expired()
    {
        var counted = new ConcurrentQueue<string?>();
        using var listener = new MeterListener();
        listener.InstrumentPublished = (instrument, subscribed) =>
        {
            if (instrument.Name == "pricing.desk_marks.changes")
            {
                subscribed.EnableMeasurementEvents(instrument);
            }
        };
        listener.SetMeasurementEventCallback<long>((_, _, tags, _) =>
        {
            var underlying = (string?)null;
            var kind = (string?)null;
            foreach (var tag in tags)
            {
                underlying = tag.Key == "underlying" ? tag.Value as string : underlying;
                kind = tag.Key == "kind" ? tag.Value as string : kind;
            }

            if (underlying == "MARKSCOUNTED")
            {
                counted.Enqueue(kind);
            }
        });
        listener.Start();
        var marks = fixture.Cluster.GrainFactory.GetGrain<IDeskVolatilityMarksGrain>("MARKSCOUNTED");
        var expiry = DateOnly.FromDateTime(TestClock.Current.GetUtcNow().UtcDateTime).AddDays(66);

        (await marks.ChangeAsync(expiry, 1, 0, 0, "alice")).IsAccepted.ShouldBeTrue();
        (await marks.ChangeAsync(expiry, 5, 0, 1, "alice", "squeeze")).IsAccepted.ShouldBeTrue();
        (await marks.ChangeAsync(expiry, 31, 0, 2, "alice")).IsAccepted.ShouldBeFalse();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        timeout.CancelAfter(PricingSiloConfigurator.MarksLifetime * 3);
        while ((await marks.DescribeAsync(expiry)).Version < 3)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(200), timeout.Token);
        }

        counted.ShouldBe(["small", "large", "expired"]);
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
