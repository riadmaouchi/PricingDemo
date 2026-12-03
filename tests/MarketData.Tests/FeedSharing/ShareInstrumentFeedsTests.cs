using MarketData.Entities;
using MarketData.UseCases.FeedSharing;
using Microsoft.Extensions.Time.Testing;

namespace MarketData.Tests.FeedSharing;

public sealed class ShareInstrumentFeedsTests
{
    private static readonly DateTimeOffset RoundStart = new(2026, 11, 30, 14, 30, 0, TimeSpan.Zero);
    private static readonly FeedSharingRules Rules = FeedSharingRules.Default;

    private readonly FakeTimeProvider clock = new(RoundStart);
    private readonly InMemoryInstrumentFeedClaims claims;

    public ShareInstrumentFeedsTests() => claims = new InMemoryInstrumentFeedClaims(clock);

    private static ListedInstrumentFeed[] Listed(int count, int contracts = 100) =>
        [.. Enumerable.Range(0, count).Select(index => new ListedInstrumentFeed(new InstrumentFeed($"UND{index:D4}"), contracts))];

    private ShareInstrumentFeeds Feeder(int ordinal, IReadOnlyList<ListedInstrumentFeed> listed, IInstrumentFeedClaims? store = null) =>
        new(store ?? claims, new FixedCatalog(listed), FeederPair.OfReplica(ordinal), Rules, clock);

    private async Task FinishRoundAfterAsync(ShareInstrumentFeeds feeder, TimeSpan work, DateTimeOffset roundStart)
    {
        clock.SetUtcNow(roundStart + work);
        await feeder.FinishRoundAsync(roundStart, TestContext.Current.CancellationToken);
    }

    [Fact]
    public async Task A_feeder_finishing_its_round_early_takes_free_feeds_up_to_the_limit_of_a_round()
    {
        var feeder = Feeder(4, Listed(120));

        await FinishRoundAfterAsync(feeder, TimeSpan.FromMilliseconds(10), RoundStart);

        feeder.Assigned.Current.Count.ShouldBe(Rules.MostClaimsPerRound);
        claims.Owners.Values.ShouldAllBe(owner => owner == new FeederPair(2));
    }

    [Fact]
    public async Task A_feeder_whose_round_overran_takes_nothing()
    {
        var feeder = Feeder(4, Listed(120));

        await FinishRoundAfterAsync(feeder, TimeSpan.FromMilliseconds(300), RoundStart);

        feeder.Assigned.Current.ShouldBeEmpty();
        claims.Owners.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_feeder_stops_taking_when_the_time_of_its_round_is_spent()
    {
        var feeder = Feeder(4, Listed(120), new ClaimsTakingTime(claims, clock, TimeSpan.FromMilliseconds(30)));

        await FinishRoundAfterAsync(feeder, TimeSpan.FromMilliseconds(10), RoundStart);

        feeder.Assigned.Current.Count.ShouldBe(8);
    }

    [Fact]
    public async Task The_partner_relays_exactly_what_its_pair_took()
    {
        var listed = Listed(30);
        var first = Feeder(4, listed);
        var partner = Feeder(5, listed);
        var other = Feeder(6, listed);

        await FinishRoundAfterAsync(first, TimeSpan.FromMilliseconds(5), RoundStart);
        await FinishRoundAfterAsync(other, TimeSpan.FromMilliseconds(6), RoundStart);
        await FinishRoundAfterAsync(partner, TimeSpan.FromMilliseconds(7), RoundStart);
        var lastedBeyondItsTimeToTake = RoundStart + Rules.RoundInterval;
        await FinishRoundAfterAsync(first, Rules.RoundInterval + TimeSpan.FromMilliseconds(1), lastedBeyondItsTimeToTake);

        first.Assigned.Current.Count.ShouldBe(2 * Rules.MostClaimsPerRound);
        partner.Assigned.Current.ShouldBe(first.Assigned.Current, ignoreOrder: true);
        other.Assigned.Current.Count.ShouldBe(Rules.MostClaimsPerRound);
        other.Assigned.Current.Overlaps(first.Assigned.Current).ShouldBeFalse();
    }

    [Fact]
    public async Task An_offered_feed_moves_to_the_first_feeder_of_another_pair_and_its_old_pair_relays_it_a_little_longer()
    {
        var listed = Listed(1);
        var feed = listed[0].Feed;
        var giving = Feeder(0, listed);
        var taking = Feeder(2, listed);
        await FinishRoundAfterAsync(giving, TimeSpan.FromMilliseconds(5), RoundStart);
        await claims.OfferAsync(feed, new FeederPair(0), TestContext.Current.CancellationToken);

        var nextRound = RoundStart + Rules.RoundInterval;
        await FinishRoundAfterAsync(taking, TimeSpan.FromMilliseconds(5), nextRound);
        await FinishRoundAfterAsync(giving, TimeSpan.FromMilliseconds(6), nextRound);

        claims.Owners[feed].ShouldBe(new FeederPair(1));
        taking.Assigned.Current.ShouldContain(feed);
        giving.Assigned.Current.ShouldContain(feed);

        var afterTheOverlap = nextRound + Rules.HandOverOverlap + Rules.RoundInterval;
        await FinishRoundAfterAsync(giving, TimeSpan.FromMilliseconds(6), afterTheOverlap);

        giving.Assigned.Current.ShouldNotContain(feed);
    }

    [Fact]
    public async Task A_pair_whose_rounds_keep_overrunning_offers_its_largest_settled_feed_and_keeps_relaying_it()
    {
        ListedInstrumentFeed[] listed = [new(new InstrumentFeed("SPY"), 40_000), new(new InstrumentFeed("ACME"), 60)];
        var feeder = Feeder(0, listed);
        var round = RoundStart;
        while (round < RoundStart + Rules.SettlingTime)
        {
            await FinishRoundAfterAsync(feeder, TimeSpan.FromMilliseconds(5), round);
            round += TimeSpan.FromSeconds(1);
        }

        foreach (var _ in Enumerable.Range(0, Rules.OverrunsBeforeOffering))
        {
            await FinishRoundAfterAsync(feeder, TimeSpan.FromMilliseconds(400), round);
            round += TimeSpan.FromMilliseconds(500);
        }

        var spy = (await claims.ReadAsync([new InstrumentFeed("SPY")], TestContext.Current.CancellationToken))[new InstrumentFeed("SPY")];
        spy.ShouldBe(new FeedClaim(new FeederPair(0), IsOffered: true));
        feeder.Assigned.Current.ShouldContain(new InstrumentFeed("SPY"));
    }

    [Fact]
    public async Task A_claim_survives_while_one_member_of_its_pair_keeps_renewing_it()
    {
        var listed = Listed(3);
        var first = Feeder(4, listed);
        var partner = Feeder(5, listed);
        await FinishRoundAfterAsync(first, TimeSpan.FromMilliseconds(5), RoundStart);

        var round = RoundStart;
        foreach (var _ in Enumerable.Range(0, 120))
        {
            round += Rules.RoundInterval;
            await FinishRoundAfterAsync(partner, TimeSpan.FromMilliseconds(5), round);
        }

        claims.Owners.Count.ShouldBe(3);
        claims.Owners.Values.ShouldAllBe(owner => owner == new FeederPair(2));
    }

    [Fact]
    public async Task A_feeder_that_never_reached_the_claims_relays_every_feed()
    {
        var listed = Listed(80);
        claims.IsReachable = false;
        var feeder = Feeder(4, listed);

        await FinishRoundAfterAsync(feeder, TimeSpan.FromMilliseconds(5), RoundStart);

        feeder.Assigned.Current.Count.ShouldBe(80);
    }

    [Fact]
    public async Task A_feeder_keeps_what_it_relays_while_the_claims_do_not_answer()
    {
        var feeder = Feeder(4, Listed(80));
        await FinishRoundAfterAsync(feeder, TimeSpan.FromMilliseconds(5), RoundStart);
        var relayed = feeder.Assigned.Current;

        claims.IsReachable = false;
        await FinishRoundAfterAsync(feeder, TimeSpan.FromMilliseconds(5), RoundStart + TimeSpan.FromMinutes(1));

        feeder.Assigned.Current.ShouldBe(relayed, ignoreOrder: true);
    }

    private sealed class FixedCatalog(IReadOnlyList<ListedInstrumentFeed> listed) : IInstrumentFeedCatalog
    {
        public Task<IReadOnlyList<ListedInstrumentFeed>> ListAsync(CancellationToken cancellationToken) => Task.FromResult(listed);
    }

    private sealed class ClaimsTakingTime(IInstrumentFeedClaims inner, FakeTimeProvider clock, TimeSpan perTake) : IInstrumentFeedClaims
    {
        public Task<IReadOnlyDictionary<InstrumentFeed, FeedClaim>> ReadAsync(IReadOnlyList<InstrumentFeed> feeds, CancellationToken cancellationToken) =>
            inner.ReadAsync(feeds, cancellationToken);

        public Task<bool> TryTakeAsync(InstrumentFeed feed, FeederPair pair, TimeSpan lease, CancellationToken cancellationToken)
        {
            clock.Advance(perTake);
            return inner.TryTakeAsync(feed, pair, lease, cancellationToken);
        }

        public Task RenewAsync(IReadOnlyCollection<InstrumentFeed> feeds, FeederPair pair, TimeSpan lease, CancellationToken cancellationToken) =>
            inner.RenewAsync(feeds, pair, lease, cancellationToken);

        public Task<bool> OfferAsync(InstrumentFeed feed, FeederPair pair, CancellationToken cancellationToken) => inner.OfferAsync(feed, pair, cancellationToken);
    }
}
