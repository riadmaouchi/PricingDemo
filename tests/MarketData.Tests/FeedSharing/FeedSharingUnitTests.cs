using MarketData.Entities;
using MarketData.UseCases;
using MarketData.UseCases.FeedSharing;
using Microsoft.Extensions.Time.Testing;

namespace MarketData.Tests.FeedSharing;

public sealed class FeedSharingUnitTests
{
    private static readonly DateTimeOffset RoundStart = new(2026, 11, 30, 14, 30, 0, TimeSpan.Zero);
    private static readonly FeedSharingRules Rules = FeedSharingRules.Default;
    private static readonly DateOnly Expiry = new(2026, 12, 18);

    private readonly FakeTimeProvider clock = new(RoundStart);

    [Fact]
    public void Replacing_the_same_feeds_and_split_keeps_the_version_and_the_pending_signal()
    {
        var assigned = new AssignedInstrumentFeeds();
        assigned.Replace([new InstrumentFeed("SPY")], ["SPY"]);
        var version = assigned.Snapshot.Version;

        assigned.Replace([new InstrumentFeed("SPY")], ["SPY"]);

        assigned.Snapshot.Version.ShouldBe(version);
        assigned.ChangedAfter(version).IsCompleted.ShouldBeFalse();
    }

    [Fact]
    public void A_new_split_alone_is_a_change_signalled_once_with_the_next_version()
    {
        var assigned = new AssignedInstrumentFeeds();
        assigned.Replace([new InstrumentFeed("SPY")], []);
        var version = assigned.Snapshot.Version;
        var signal = assigned.ChangedAfter(version);

        assigned.Replace([new InstrumentFeed("SPY")], ["SPY"]);

        signal.IsCompleted.ShouldBeTrue();
        assigned.Snapshot.Version.ShouldBe(version + 1);
        assigned.Snapshot.SplitUnderlyings.ShouldBe(["SPY"]);
        assigned.ChangedAfter(version).IsCompleted.ShouldBeTrue();
        assigned.ChangedAfter(version + 1).IsCompleted.ShouldBeFalse();
    }

    [Fact]
    public void Feeds_replaced_without_a_split_keep_the_previous_split()
    {
        var assigned = new AssignedInstrumentFeeds();
        assigned.Replace([new InstrumentFeed("SPY", Expiry)], ["SPY"]);

        assigned.Replace([new InstrumentFeed("SPY", Expiry), new InstrumentFeed("QQQ")]);

        assigned.Snapshot.SplitUnderlyings.ShouldBe(["SPY"]);
        assigned.Current.Count.ShouldBe(2);
    }

    [Fact]
    public void Shared_underlyings_list_option_underlyings_once_and_spots_only_for_whole_underlyings_in_order()
    {
        var assigned = new AssignedInstrumentFeeds();
        assigned.Replace([new InstrumentFeed("SPY", Expiry), new InstrumentFeed("SPY", Expiry.AddDays(7)), new InstrumentFeed("QQQ"), new InstrumentFeed("AAPL")], ["SPY"]);
        var shared = new SharedUnderlyings(assigned);

        shared.CurrentOptionUnderlyings().ShouldBe(["AAPL", "QQQ", "SPY"]);
        shared.CurrentSpotUnderlyings().ShouldBe(["AAPL", "QQQ"]);
    }

    [Fact]
    public void A_split_underlying_relays_only_the_expiries_it_holds_and_a_whole_one_relays_every_expiry()
    {
        var assigned = new AssignedInstrumentFeeds();
        assigned.Replace([new InstrumentFeed("SPY", Expiry), new InstrumentFeed("SPY"), new InstrumentFeed("QQQ")], ["SPY"]);
        var shared = new SharedUnderlyings(assigned);

        shared.RelaysChain("SPY", Expiry).ShouldBeTrue();
        shared.RelaysChain("SPY", Expiry.AddDays(7)).ShouldBeFalse();
        shared.RelaysChain("QQQ", Expiry.AddDays(7)).ShouldBeTrue();
        shared.RelaysChain("AAPL", Expiry).ShouldBeFalse();
    }

    [Fact]
    public void Covered_forwarding_takes_copies_sees_the_link_and_releases_what_is_due()
    {
        var chain = Enumerable.Range(0, 100).Select(index => $"UND{index}:2026-12-19").First(key => EdgePartitions.ResponsibleMemberOf(key) == 0);
        var partner = new CoveredForwarding<string>(memberOfPair: 1, TimeSpan.FromMilliseconds(50));
        var copy = new ForwardedChain("deribit", chain, RoundStart);

        partner.Receive(copy, "copy", RoundStart).ShouldBe(CopyDecision.CoverLater);
        partner.DueForCover(RoundStart.AddMilliseconds(50)).ShouldBe(["copy"]);
        partner.Receive(copy with { NewestQuote = RoundStart.AddSeconds(1) }, "next", RoundStart).ShouldBe(CopyDecision.CoverLater);
        partner.SawForwarded(copy with { NewestQuote = RoundStart.AddSeconds(1) });
        partner.DueForCover(RoundStart.AddSeconds(5)).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_feeder_with_nothing_to_take_reads_the_claims_again_only_once_its_renewal_is_due()
    {
        var store = new CountingClaims(new InMemoryInstrumentFeedClaims(clock));
        ListedInstrumentFeed[] listed = [new(new InstrumentFeed("SPY"), 100)];
        var owner = Sharing(2, listed, store);
        var other = Sharing(4, listed, store);
        await FinishAfterAsync(owner, RoundStart);
        await FinishAfterAsync(other, RoundStart);
        var reads = store.Reads;

        await FinishAfterAsync(other, RoundStart + Rules.RoundInterval);
        store.Reads.ShouldBe(reads);

        await FinishAfterAsync(other, RoundStart + Rules.RenewalInterval + Rules.RoundInterval);
        store.Reads.ShouldBe(reads + 1);
    }

    [Fact]
    public async Task A_feed_offered_by_another_pair_keeps_every_round_reading_the_claims()
    {
        var memory = new InMemoryInstrumentFeedClaims(clock);
        var store = new CountingClaims(memory);
        ListedInstrumentFeed[] listed = [new(new InstrumentFeed("SPY"), 100), new(new InstrumentFeed("QQQ"), 50)];
        await memory.TryTakeAsync(new InstrumentFeed("SPY"), new FeederPair(9), Rules.Lease, TestContext.Current.CancellationToken);
        await memory.TryTakeAsync(new InstrumentFeed("QQQ"), new FeederPair(9), Rules.Lease, TestContext.Current.CancellationToken);
        await memory.OfferAsync(new InstrumentFeed("SPY"), new FeederPair(9), TestContext.Current.CancellationToken);
        var other = Sharing(4, listed, store);

        await FinishAfterAsync(other, RoundStart, TimeSpan.FromMilliseconds(300));
        var reads = store.Reads;
        await FinishAfterAsync(other, RoundStart + Rules.RoundInterval, TimeSpan.FromMilliseconds(300));

        store.Reads.ShouldBe(reads + 1);
    }

    [Fact]
    public async Task The_largest_feeds_are_claimed_first_and_equal_sizes_follow_their_key()
    {
        ListedInstrumentFeed[] listed =
        [
            .. Enumerable.Range(0, 12).Select(index => new ListedInstrumentFeed(new InstrumentFeed($"SMALL{index:D2}"), 10)),
            new(new InstrumentFeed("BIG-B"), 900),
            new(new InstrumentFeed("BIG-A"), 900),
            new(new InstrumentFeed("MEDIUM"), 500),
        ];
        var feeder = Sharing(0, listed, new InMemoryInstrumentFeedClaims(clock));

        await FinishAfterAsync(feeder, RoundStart);

        feeder.Assigned.Current.ShouldContain(new InstrumentFeed("BIG-A"));
        feeder.Assigned.Current.ShouldContain(new InstrumentFeed("BIG-B"));
        feeder.Assigned.Current.ShouldContain(new InstrumentFeed("MEDIUM"));
        feeder.Assigned.Current.Count(feed => feed.UnderlyingSymbol.StartsWith("SMALL", StringComparison.Ordinal)).ShouldBe(Rules.MostClaimsPerRound - 3);
        feeder.Assigned.Current.ShouldContain(new InstrumentFeed("SMALL00"));
        feeder.Assigned.Current.ShouldNotContain(new InstrumentFeed("SMALL11"));
    }

    [Fact]
    public async Task Underlyings_listed_by_expiry_are_split_and_whole_ones_are_not()
    {
        ListedInstrumentFeed[] listed = [new(new InstrumentFeed("SPX"), 0), new(new InstrumentFeed("SPX", Expiry), 6_000), new(new InstrumentFeed("AAPL"), 400)];
        var feeder = Sharing(0, listed, new InMemoryInstrumentFeedClaims(clock));

        await FinishAfterAsync(feeder, RoundStart);

        feeder.Assigned.Snapshot.SplitUnderlyings.ShouldBe(["SPX"]);
    }

    [Fact]
    public async Task A_lost_feed_is_relayed_until_the_overlap_ends_and_not_one_tick_longer()
    {
        var memory = new InMemoryInstrumentFeedClaims(clock);
        ListedInstrumentFeed[] listed = [new(new InstrumentFeed("SPY"), 100)];
        var feeder = Sharing(0, listed, memory);
        await FinishAfterAsync(feeder, RoundStart);
        await memory.OfferAsync(new InstrumentFeed("SPY"), new FeederPair(0), TestContext.Current.CancellationToken);
        await memory.TryTakeAsync(new InstrumentFeed("SPY"), new FeederPair(3), Rules.Lease, TestContext.Current.CancellationToken);
        var overrunningRound = TimeSpan.FromMilliseconds(300);
        var lostAt = RoundStart + Rules.RenewalInterval + Rules.RoundInterval;
        var seenLostAt = lostAt + overrunningRound;

        await FinishAfterAsync(feeder, lostAt, overrunningRound);
        feeder.Assigned.Current.ShouldContain(new InstrumentFeed("SPY"));

        await FinishAfterAsync(feeder, seenLostAt + Rules.HandOverOverlap - overrunningRound - (2 * Rules.RenewalInterval), overrunningRound);
        feeder.Assigned.Current.ShouldContain(new InstrumentFeed("SPY"));

        await FinishAfterAsync(feeder, seenLostAt + Rules.HandOverOverlap - overrunningRound, overrunningRound);
        feeder.Assigned.Current.ShouldNotContain(new InstrumentFeed("SPY"));
    }

    [Fact]
    public async Task A_feed_taken_in_this_round_is_relayed_at_once()
    {
        var feeder = Sharing(0, [new ListedInstrumentFeed(new InstrumentFeed("SPY"), 100)], new InMemoryInstrumentFeedClaims(clock));

        await FinishAfterAsync(feeder, RoundStart);

        feeder.Assigned.Current.ShouldBe([new InstrumentFeed("SPY")]);
    }

    [Fact]
    public void A_settled_feed_is_offered_exactly_when_its_settling_time_ends_and_ties_follow_the_key()
    {
        var history = Overloaded();
        HeldFeed[] held =
        [
            new(new ListedInstrumentFeed(new InstrumentFeed("SPY-B"), 900), RoundStart - Rules.SettlingTime, false),
            new(new ListedInstrumentFeed(new InstrumentFeed("SPY-A"), 900), RoundStart - Rules.SettlingTime, false),
            new(new ListedInstrumentFeed(new InstrumentFeed("QQQ"), 50), RoundStart - Rules.SettlingTime + TimeSpan.FromTicks(1), false),
        ];

        history.FeedToOffer(held, RoundStart).ShouldBe(new ListedInstrumentFeed(new InstrumentFeed("SPY-A"), 900));
        history.FeedToOffer([held[2], held[2] with { Listed = new ListedInstrumentFeed(new InstrumentFeed("IWM"), 40) }], RoundStart).ShouldBeNull();
    }

    [Fact]
    public void After_an_offer_the_pair_waits_its_pause_before_offering_again()
    {
        var history = Overloaded();
        HeldFeed[] held =
        [
            new(new ListedInstrumentFeed(new InstrumentFeed("SPY"), 900), RoundStart - Rules.SettlingTime, false),
            new(new ListedInstrumentFeed(new InstrumentFeed("QQQ"), 50), RoundStart - Rules.SettlingTime, false),
        ];
        history.RecordOffer(RoundStart);
        history.FeedToOffer(held, RoundStart + Rules.PauseAfterOffering).ShouldBeNull();
        foreach (var _ in Enumerable.Range(0, Rules.RoundsWatched))
        {
            history.Record(true);
        }

        history.FeedToOffer(held, RoundStart + Rules.PauseAfterOffering - TimeSpan.FromTicks(1)).ShouldBeNull();
        history.FeedToOffer(held, RoundStart + Rules.PauseAfterOffering).ShouldNotBeNull();
    }

    [Fact]
    public async Task A_catalogue_that_fails_changes_nothing_and_a_cancelled_one_stops_the_round()
    {
        var feeder = new ShareInstrumentFeeds(new InMemoryInstrumentFeedClaims(clock), new FailingCatalog(new InvalidOperationException("instruments down")), new FeederPair(0), Rules, clock);
        var cancelled = new ShareInstrumentFeeds(new InMemoryInstrumentFeedClaims(clock), new FailingCatalog(new OperationCanceledException()), new FeederPair(0), Rules, clock);

        await FinishAfterAsync(feeder, RoundStart);
        await Should.ThrowAsync<OperationCanceledException>(() => FinishAfterAsync(cancelled, RoundStart));

        feeder.Assigned.Current.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_feeder_never_tries_to_take_a_feed_another_pair_holds_without_offering_it()
    {
        var memory = new InMemoryInstrumentFeedClaims(clock);
        var store = new CountingClaims(memory);
        await memory.TryTakeAsync(new InstrumentFeed("SPY"), new FeederPair(9), Rules.Lease, TestContext.Current.CancellationToken);
        var feeder = Sharing(0, [new ListedInstrumentFeed(new InstrumentFeed("SPY"), 900), new ListedInstrumentFeed(new InstrumentFeed("QQQ"), 50)], store);

        await FinishAfterAsync(feeder, RoundStart);

        store.TakenAttempts.ShouldBe([new InstrumentFeed("QQQ")]);
    }

    [Fact]
    public async Task An_overloaded_pair_offers_one_feed_then_waits_its_pause_however_overloaded_it_stays()
    {
        var memory = new InMemoryInstrumentFeedClaims(clock);
        var store = new CountingClaims(memory);
        var feeder = Sharing(0, [new ListedInstrumentFeed(new InstrumentFeed("SPY"), 900), new ListedInstrumentFeed(new InstrumentFeed("QQQ"), 50)], store);
        await FinishAfterAsync(feeder, RoundStart);
        var overrun = Rules.RoundInterval + TimeSpan.FromMilliseconds(50);

        var roundsUntilSettled = (int)(Rules.SettlingTime / Rules.RenewalInterval) + 1;
        foreach (var round in Enumerable.Range(1, roundsUntilSettled))
        {
            await FinishAfterAsync(feeder, RoundStart + (round * Rules.RenewalInterval));
        }

        var settled = RoundStart + ((roundsUntilSettled + 1) * Rules.RenewalInterval);
        foreach (var round in Enumerable.Range(0, 12))
        {
            await FinishAfterAsync(feeder, settled + (round * Rules.RenewalInterval), overrun);
        }

        store.Offers.ShouldBe(1);
    }

    [Fact]
    public void Rounds_start_on_the_next_multiple_of_their_interval()
    {
        RelayOptionChainQuotes.NextRoundAt(RoundStart.AddMilliseconds(100), TimeSpan.FromMilliseconds(250)).ShouldBe(RoundStart.AddMilliseconds(250));
        RelayOptionChainQuotes.NextRoundAt(RoundStart.AddMilliseconds(260), TimeSpan.FromMilliseconds(250)).ShouldBe(RoundStart.AddMilliseconds(500));
        RelayOptionChainQuotes.NextRoundAt(RoundStart, TimeSpan.FromMilliseconds(250)).ShouldBe(RoundStart.AddMilliseconds(250));
    }

    private static RelayRoundHistory Overloaded()
    {
        var history = new RelayRoundHistory(Rules);
        foreach (var _ in Enumerable.Range(0, Rules.RoundsWatched))
        {
            history.Record(true);
        }

        return history;
    }

    private ShareInstrumentFeeds Sharing(int ordinal, IReadOnlyList<ListedInstrumentFeed> listed, IInstrumentFeedClaims store) =>
        new(store, new FixedCatalog(listed), FeederPair.OfReplica(ordinal), Rules, clock);

    private async Task FinishAfterAsync(ShareInstrumentFeeds feeder, DateTimeOffset roundStart, TimeSpan? work = null)
    {
        clock.SetUtcNow(roundStart + (work ?? TimeSpan.FromMilliseconds(10)));
        await feeder.FinishRoundAsync(roundStart, TestContext.Current.CancellationToken);
    }

    private sealed class FixedCatalog(IReadOnlyList<ListedInstrumentFeed> listed) : IInstrumentFeedCatalog
    {
        public Task<IReadOnlyList<ListedInstrumentFeed>> ListAsync(CancellationToken cancellationToken) => Task.FromResult(listed);
    }

    private sealed class FailingCatalog(Exception failure) : IInstrumentFeedCatalog
    {
        public Task<IReadOnlyList<ListedInstrumentFeed>> ListAsync(CancellationToken cancellationToken) => Task.FromException<IReadOnlyList<ListedInstrumentFeed>>(failure);
    }

    private sealed class CountingClaims(IInstrumentFeedClaims inner) : IInstrumentFeedClaims
    {
        public int Reads { get; private set; }

        public int Offers { get; private set; }

        public List<InstrumentFeed> TakenAttempts { get; } = [];

        public Task<IReadOnlyDictionary<InstrumentFeed, FeedClaim>> ReadAsync(IReadOnlyList<InstrumentFeed> feeds, CancellationToken cancellationToken)
        {
            Reads++;
            return inner.ReadAsync(feeds, cancellationToken);
        }

        public Task<bool> TryTakeAsync(InstrumentFeed feed, FeederPair pair, TimeSpan lease, CancellationToken cancellationToken)
        {
            TakenAttempts.Add(feed);
            return inner.TryTakeAsync(feed, pair, lease, cancellationToken);
        }

        public Task RenewAsync(IReadOnlyCollection<InstrumentFeed> feeds, FeederPair pair, TimeSpan lease, CancellationToken cancellationToken) => inner.RenewAsync(feeds, pair, lease, cancellationToken);

        public Task<bool> OfferAsync(InstrumentFeed feed, FeederPair pair, CancellationToken cancellationToken)
        {
            Offers++;
            return inner.OfferAsync(feed, pair, cancellationToken);
        }
    }
}
