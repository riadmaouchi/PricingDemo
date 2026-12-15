using MarketData.Entities;
using MarketData.UseCases.FeedSharing;

namespace MarketData.ContractTests;

public abstract class InstrumentFeedClaimsContract
{
    private static readonly TimeSpan LongLease = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan ShortLease = TimeSpan.FromMilliseconds(400);
    private static readonly TimeSpan PatienceForExpiry = TimeSpan.FromSeconds(10);

    protected abstract IInstrumentFeedClaims Claims { get; }

    private static InstrumentFeed AFeed() => new($"UND{Guid.NewGuid():N}", new DateOnly(2026, 12, 19));

    private static CancellationToken Cancellation => TestContext.Current.CancellationToken;

    private async Task<FeedClaim?> ClaimOfAsync(InstrumentFeed feed) =>
        (await Claims.ReadAsync([feed], Cancellation)).TryGetValue(feed, out var claim) ? claim : null;

    [Fact]
    public async Task A_free_feed_goes_to_exactly_one_of_the_pairs_racing_for_it()
    {
        var feed = AFeed();

        var outcomes = await Task.WhenAll(Enumerable.Range(0, 32).Select(attempt => Claims.TryTakeAsync(feed, new FeederPair(attempt % 4), LongLease, Cancellation)));

        outcomes.Count(isTaken => isTaken).ShouldBe(1);
        (await ClaimOfAsync(feed)).ShouldBe(new FeedClaim(new FeederPair(Array.IndexOf(outcomes, true) % 4), IsOffered: false));
    }

    [Fact]
    public async Task A_taken_feed_is_taken_again_by_nobody_not_even_its_own_pair()
    {
        var feed = AFeed();
        await Claims.TryTakeAsync(feed, new FeederPair(1), LongLease, Cancellation);

        (await Claims.TryTakeAsync(feed, new FeederPair(2), LongLease, Cancellation)).ShouldBeFalse();
        (await Claims.TryTakeAsync(feed, new FeederPair(1), LongLease, Cancellation)).ShouldBeFalse();
        (await ClaimOfAsync(feed)).ShouldBe(new FeedClaim(new FeederPair(1), IsOffered: false));
    }

    [Fact]
    public async Task A_claim_nobody_renews_frees_its_feed_after_its_lease()
    {
        var feed = AFeed();
        await Claims.TryTakeAsync(feed, new FeederPair(1), ShortLease, Cancellation);

        await WaitUntilAsync(async () => await ClaimOfAsync(feed) is null);

        (await Claims.TryTakeAsync(feed, new FeederPair(3), LongLease, Cancellation)).ShouldBeTrue();
    }

    [Fact]
    public async Task Only_the_owning_pair_extends_a_claim()
    {
        var owned = AFeed();
        var renewedByAnother = AFeed();
        await Claims.TryTakeAsync(owned, new FeederPair(1), ShortLease, Cancellation);
        await Claims.TryTakeAsync(renewedByAnother, new FeederPair(1), ShortLease, Cancellation);

        await Claims.RenewAsync([owned], new FeederPair(1), LongLease, Cancellation);
        await Claims.RenewAsync([renewedByAnother], new FeederPair(2), LongLease, Cancellation);

        await WaitUntilAsync(async () => await ClaimOfAsync(renewedByAnother) is null);
        (await ClaimOfAsync(owned)).ShouldBe(new FeedClaim(new FeederPair(1), IsOffered: false));
    }

    [Fact]
    public async Task Only_the_owning_pair_offers_a_feed_which_stays_its_own_until_another_pair_takes_it()
    {
        var feed = AFeed();
        await Claims.TryTakeAsync(feed, new FeederPair(1), LongLease, Cancellation);

        (await Claims.OfferAsync(feed, new FeederPair(2), Cancellation)).ShouldBeFalse();
        (await Claims.OfferAsync(feed, new FeederPair(1), Cancellation)).ShouldBeTrue();
        (await Claims.OfferAsync(feed, new FeederPair(1), Cancellation)).ShouldBeFalse();
        (await ClaimOfAsync(feed)).ShouldBe(new FeedClaim(new FeederPair(1), IsOffered: true));
        (await Claims.TryTakeAsync(feed, new FeederPair(1), LongLease, Cancellation)).ShouldBeFalse();

        (await Claims.TryTakeAsync(feed, new FeederPair(3), LongLease, Cancellation)).ShouldBeTrue();
        (await ClaimOfAsync(feed)).ShouldBe(new FeedClaim(new FeederPair(3), IsOffered: false));
    }

    [Fact]
    public async Task An_offered_feed_is_still_renewed_by_its_pair_while_nobody_takes_it()
    {
        var feed = AFeed();
        await Claims.TryTakeAsync(feed, new FeederPair(1), ShortLease, Cancellation);
        await Claims.OfferAsync(feed, new FeederPair(1), Cancellation);

        await Claims.RenewAsync([feed], new FeederPair(1), LongLease, Cancellation);

        var observedFor = TestClock.Current.GetUtcNow() + (ShortLease * 2);
        while (TestClock.Current.GetUtcNow() < observedFor)
        {
            (await ClaimOfAsync(feed)).ShouldBe(new FeedClaim(new FeederPair(1), IsOffered: true));
        }
    }

    [Fact]
    public async Task Claims_are_read_for_thousands_of_feeds_at_once()
    {
        InstrumentFeed[] feeds = [.. Enumerable.Range(0, 2_500).Select(_ => AFeed())];
        foreach (var feed in feeds.Where((_, index) => index % 3 == 0))
        {
            await Claims.TryTakeAsync(feed, new FeederPair(2), LongLease, Cancellation);
        }

        var claims = await Claims.ReadAsync(feeds, Cancellation);

        claims.Keys.ShouldBe(feeds.Where((_, index) => index % 3 == 0), ignoreOrder: true);
        claims.Values.ShouldAllBe(claim => claim == new FeedClaim(new FeederPair(2), false));
    }

    private static async Task WaitUntilAsync(Func<Task<bool>> condition)
    {
        var giveUpAt = TestClock.Current.GetUtcNow() + PatienceForExpiry;
        while (!await condition())
        {
            if (TestClock.Current.GetUtcNow() > giveUpAt)
            {
                throw new TimeoutException("The claim was still there after its lease.");
            }

            await Task.Yield();
        }
    }
}
