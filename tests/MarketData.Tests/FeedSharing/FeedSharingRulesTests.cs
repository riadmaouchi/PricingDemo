using FsCheck.Xunit;
using MarketData.Entities;

namespace MarketData.Tests.FeedSharing;

public sealed class FeedSharingRulesTests
{
    private static readonly DateOnly December = new(2026, 12, 19);
    private static readonly DateOnly January = new(2027, 1, 15);
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 14, 30, 0, TimeSpan.Zero);
    private static readonly FeedSharingRules Rules = FeedSharingRules.Default;

    private static HeldFeed Held(string underlying, int contracts, TimeSpan heldFor, bool isOffered = false) =>
        new(new ListedInstrumentFeed(new InstrumentFeed(underlying), contracts), Now - heldFor, isOffered);

    [Fact]
    public void A_large_underlying_is_split_by_expiry_and_a_small_one_stays_a_single_feed()
    {
        var feeds = InstrumentFeedSplitting.FeedsOf(
            [
                new ListedExpiry("SPY", December, 30_000), new ListedExpiry("SPY", January, 12_000),
                new ListedExpiry("ACME", December, 40), new ListedExpiry("ACME", January, 20),
            ],
            largestUnsplitUnderlying: 5_000);

        feeds.ShouldBe([
            new ListedInstrumentFeed(new InstrumentFeed("ACME"), 60),
            new ListedInstrumentFeed(new InstrumentFeed("SPY"), 0),
            new ListedInstrumentFeed(new InstrumentFeed("SPY", December), 30_000),
            new ListedInstrumentFeed(new InstrumentFeed("SPY", January), 12_000),
        ]);
        feeds.Where(feed => feed.Feed.CarriesTheSpot).Select(feed => feed.Feed.UnderlyingSymbol).ShouldBe(["ACME", "SPY"]);
    }

    [Fact]
    public void An_underlying_listing_exactly_the_threshold_is_not_split()
    {
        InstrumentFeedSplitting.FeedsOf([new ListedExpiry("IWM", December, 5_000)], largestUnsplitUnderlying: 5_000)
            .ShouldBe([new ListedInstrumentFeed(new InstrumentFeed("IWM"), 5_000)]);
    }

    [Fact]
    public void The_key_of_a_feed_names_its_underlying_and_expiry_whatever_the_venue()
    {
        new InstrumentFeed("SPY", December).Key.ShouldBe("SPY:2026-12-19");
        new InstrumentFeed("BTC").Key.ShouldBe("BTC");
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(1, 0)]
    [InlineData(2, 1)]
    [InlineData(7, 3)]
    public void Two_consecutive_replicas_form_a_pair(int ordinal, int pair)
    {
        FeederPair.OfReplica(ordinal).ShouldBe(new FeederPair(pair));
    }

    [Fact]
    public void A_negative_replica_ordinal_is_refused()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => FeederPair.OfReplica(-1));
    }

    [Fact]
    public void Every_feeder_starts_its_next_round_at_the_same_clock_instant()
    {
        Rules.NextRoundAt(Now.AddMilliseconds(10)).ShouldBe(Now.AddMilliseconds(250));
        Rules.NextRoundAt(Now.AddMilliseconds(249)).ShouldBe(Now.AddMilliseconds(250));
        Rules.NextRoundAt(Now).ShouldBe(Now.AddMilliseconds(250));
    }

    [Fact]
    public void A_round_overruns_when_its_work_ends_after_the_next_round_should_have_started()
    {
        Rules.OverranRound(Now, Now.AddMilliseconds(250)).ShouldBeFalse();
        Rules.OverranRound(Now, Now.AddMilliseconds(251)).ShouldBeTrue();
    }

    [Fact]
    public void A_feeder_whose_rounds_overrun_three_times_in_four_offers_its_largest_settled_feed()
    {
        var history = new RelayRoundHistory(Rules);
        foreach (var overran in new[] { true, false, true, true })
        {
            history.Record(overran);
        }

        history.FeedToOffer([Held("AAPL", 9_000, TimeSpan.FromHours(1)), Held("SPY", 40_000, TimeSpan.FromHours(1)), Held("ACME", 60, TimeSpan.FromHours(1))], Now)
            .ShouldBe(new ListedInstrumentFeed(new InstrumentFeed("SPY"), 40_000));
    }

    [Fact]
    public void A_feeder_keeping_up_offers_nothing()
    {
        var history = new RelayRoundHistory(Rules);
        foreach (var overran in new[] { true, false, false, true })
        {
            history.Record(overran);
        }

        history.FeedToOffer([Held("AAPL", 9_000, TimeSpan.FromHours(1)), Held("SPY", 40_000, TimeSpan.FromHours(1))], Now).ShouldBeNull();
    }

    [Fact]
    public void Only_the_last_rounds_watched_count()
    {
        var history = new RelayRoundHistory(Rules);
        foreach (var overran in new[] { true, true, true, false, false, false, false })
        {
            history.Record(overran);
        }

        history.IsOverloaded.ShouldBeFalse();
    }

    [Fact]
    public void A_feed_just_moved_or_already_offered_is_never_offered_again()
    {
        var history = Overloaded();

        history.FeedToOffer(
            [Held("SPY", 40_000, TimeSpan.FromMinutes(1)), Held("QQQ", 30_000, TimeSpan.FromHours(1), isOffered: true), Held("AAPL", 9_000, TimeSpan.FromHours(1))],
            Now).ShouldBe(new ListedInstrumentFeed(new InstrumentFeed("AAPL"), 9_000));
    }

    [Fact]
    public void A_feeder_holding_a_single_feed_keeps_it()
    {
        Overloaded().FeedToOffer([Held("SPY", 40_000, TimeSpan.FromHours(1))], Now).ShouldBeNull();
    }

    [Fact]
    public void After_offering_a_feeder_waits_before_offering_another_and_starts_watching_its_rounds_again()
    {
        var history = Overloaded();
        history.RecordOffer(Now);
        foreach (var _ in Enumerable.Range(0, 4))
        {
            history.Record(true);
        }

        var held = new[] { Held("SPY", 40_000, TimeSpan.FromHours(1)), Held("AAPL", 9_000, TimeSpan.FromHours(1)) };
        history.FeedToOffer(held, Now.AddSeconds(29)).ShouldBeNull();
        history.FeedToOffer(held, Now.AddSeconds(30)).ShouldNotBeNull();
    }

    [Fact]
    public void Offering_forgets_the_overruns_that_caused_it()
    {
        var history = Overloaded();

        history.RecordOffer(Now);

        history.IsOverloaded.ShouldBeFalse();
    }

    [Property]
    public bool A_chain_always_falls_in_the_same_partition_within_range(string? chainKey, byte partitions)
    {
        var count = partitions % 128 + 1;
        var partition = ChainPartitions.PartitionOf(chainKey ?? "", count);
        return partition >= 0 && partition < count && partition == ChainPartitions.PartitionOf(chainKey ?? "", count);
    }

    [Fact]
    public void Chains_spread_evenly_over_the_partitions()
    {
        var counts = new int[64];
        foreach (var index in Enumerable.Range(0, 64_000))
        {
            counts[ChainPartitions.PartitionOf($"UND{index}:2026-12-19", 64)]++;
        }

        counts.Min().ShouldBeGreaterThan(850);
        counts.Max().ShouldBeLessThan(1_150);
    }

    [Fact]
    public void The_partition_of_a_chain_never_changes_between_processes()
    {
        ChainPartitions.PartitionOf("SPY:2026-12-19", 64).ShouldBe(ChainPartitions.PartitionOf("SPY:2026-12-19", 64));
        ChainPartitions.PartitionOf("BTC:2026-12-25", 64).ShouldBe(26);
    }

    [Fact]
    public void The_edge_forwards_a_chain_only_when_it_brings_a_newer_venue_timestamp()
    {
        var filter = new EdgeChainFilter();

        filter.IsNewer("opra", "SPY:2026-12-19", Now).ShouldBeTrue();
        filter.Forwarded("opra", "SPY:2026-12-19", Now);

        filter.IsNewer("opra", "SPY:2026-12-19", Now).ShouldBeFalse();
        filter.IsNewer("opra", "SPY:2026-12-19", Now.AddMilliseconds(-5)).ShouldBeFalse();
        filter.IsNewer("opra", "SPY:2026-12-19", Now.AddMilliseconds(1)).ShouldBeTrue();
        filter.IsNewer("opra", "QQQ:2026-12-19", Now).ShouldBeTrue();
    }

    [Fact]
    public void The_edge_never_moves_a_chain_back_in_time()
    {
        var filter = new EdgeChainFilter();
        filter.Forwarded("opra", "SPY", Now);

        filter.Forwarded("opra", "SPY", Now.AddSeconds(-1));

        filter.IsNewer("opra", "SPY", Now.AddMilliseconds(-500)).ShouldBeFalse();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-3)]
    public void A_chain_cannot_be_spread_over_no_partition(int partitionCount) =>
        Should.Throw<ArgumentOutOfRangeException>(() => ChainPartitions.PartitionOf("BTC:2026-12-25", partitionCount));

    private static RelayRoundHistory Overloaded()
    {
        var history = new RelayRoundHistory(Rules);
        foreach (var _ in Enumerable.Range(0, 4))
        {
            history.Record(true);
        }

        return history;
    }
}
