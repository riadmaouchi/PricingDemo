using MarketData.Entities;
using MarketData.Tests.FeedSharing;
using MarketData.UseCases.FeedSharing;
using Microsoft.Extensions.Time.Testing;

namespace MarketData.Scenarios.Tests;

public sealed class EquityOptionsTradingDaySimulation
{
    private const int Underlyings = 6_000;
    private const int ListedOptions = 1_200_000;
    private const int Feeders = 8;
    private const int LargestUnsplitUnderlying = 5_000;
    private const double RestingShareOfCapacity = 0.55;

    private static readonly DateTimeOffset Open = new(2026, 11, 30, 14, 30, 0, TimeSpan.Zero);
    private static readonly FeedSharingRules Rules = FeedSharingRules.Default;

    private readonly FakeTimeProvider clock = new(Open);
    private readonly InMemoryInstrumentFeedClaims claims;
    private readonly IReadOnlyList<ListedInstrumentFeed> listed;
    private readonly Dictionary<InstrumentFeed, int> contracts;
    private readonly double millisecondsPerContract;
    private readonly ShareInstrumentFeeds?[] feeders = new ShareInstrumentFeeds?[Feeders];
    private readonly int[] generations = new int[Feeders];
    private readonly PriorityQueue<(int Ordinal, int Generation, DateTimeOffset RoundStart), DateTimeOffset> roundEnds = new();
    private readonly Dictionary<int, (int Rounds, int Overruns)> roundsInEarningsWindow = [];
    private HashSet<InstrumentFeed> spiking = [];

    public EquityOptionsTradingDaySimulation()
    {
        claims = new InMemoryInstrumentFeedClaims(clock);
        listed = InstrumentFeedSplitting.FeedsOf(EquityOptionListings(), LargestUnsplitUnderlying);
        contracts = listed.ToDictionary(feed => feed.Feed, feed => feed.ListedContracts);
        millisecondsPerContract = RestingShareOfCapacity * (Feeders / 2.0) * Rules.RoundInterval.TotalMilliseconds / contracts.Values.Sum();
    }

    private static IEnumerable<ListedExpiry> EquityOptionListings()
    {
        var weights = Enumerable.Range(1, Underlyings).Select(rank => 1 / Math.Pow(rank, 0.85)).ToArray();
        var scale = ListedOptions / weights.Sum();
        for (var rank = 1; rank <= Underlyings; rank++)
        {
            var listedOptions = Math.Max(16, (int)(weights[rank - 1] * scale));
            var expiries = rank <= 50 ? 30 : rank <= 500 ? 15 : 8;
            for (var expiry = 0; expiry < expiries; expiry++)
            {
                yield return new ListedExpiry($"EQ{rank:D4}", new DateOnly(2026, 12, 4).AddDays(7 * expiry), Math.Max(1, listedOptions / expiries));
            }
        }
    }

    private double ActivityOf(InstrumentFeed feed, TimeSpan elapsed) =>
        (elapsed < TimeSpan.FromMinutes(3) ? 1.3 : 1.0) * (spiking.Contains(feed) && elapsed >= TimeSpan.FromMinutes(8) && elapsed < TimeSpan.FromMinutes(14) ? 8.0 : 1.0);

    private TimeSpan WorkOf(int ordinal, DateTimeOffset roundStart)
    {
        var elapsed = roundStart - Open;
        var milliseconds = 1.0 + feeders[ordinal]!.Assigned.Current.Sum(feed => contracts[feed] * ActivityOf(feed, elapsed) * millisecondsPerContract);
        return TimeSpan.FromMilliseconds(milliseconds);
    }

    private void Start(int ordinal)
    {
        generations[ordinal]++;
        feeders[ordinal] = new ShareInstrumentFeeds(claims, new FixedCatalog(listed), FeederPair.OfReplica(ordinal), Rules, clock);
        var roundStart = Rules.NextRoundAt(clock.GetUtcNow());
        roundEnds.Enqueue((ordinal, generations[ordinal], roundStart), roundStart + TimeSpan.FromMilliseconds(1));
    }

    private void Stop(int ordinal)
    {
        generations[ordinal]++;
        feeders[ordinal] = null;
    }

    private async Task RunUntilAsync(DateTimeOffset until)
    {
        while (roundEnds.TryPeek(out var round, out var endsAt) && endsAt < until)
        {
            roundEnds.Dequeue();
            if (round.Generation != generations[round.Ordinal] || feeders[round.Ordinal] is not { } feeder)
            {
                continue;
            }

            clock.SetUtcNow(endsAt > clock.GetUtcNow() ? endsAt : clock.GetUtcNow());
            CountRound(round.Ordinal, round.RoundStart, endsAt);
            await feeder.FinishRoundAsync(round.RoundStart, TestContext.Current.CancellationToken);
            var nextRound = Rules.NextRoundAt(clock.GetUtcNow());
            roundEnds.Enqueue((round.Ordinal, round.Generation, nextRound), nextRound + WorkOf(round.Ordinal, nextRound));
        }

        clock.SetUtcNow(until);
    }

    private void CountRound(int ordinal, DateTimeOffset roundStart, DateTimeOffset endsAt)
    {
        var elapsed = roundStart - Open;
        if (elapsed >= TimeSpan.FromMinutes(11) && elapsed < TimeSpan.FromMinutes(14))
        {
            var (rounds, overruns) = roundsInEarningsWindow.GetValueOrDefault(ordinal);
            roundsInEarningsWindow[ordinal] = (rounds + 1, overruns + (Rules.OverranRound(roundStart, endsAt) ? 1 : 0));
        }
    }

    private HashSet<InstrumentFeed> Relayed() =>
        [.. feeders.Where(feeder => feeder is not null).SelectMany(feeder => feeder!.Assigned.Current)];

    private double[] LoadOfEachPair(TimeSpan elapsed)
    {
        var loads = new double[Feeders / 2];
        foreach (var (feed, owner) in claims.Owners)
        {
            loads[owner.Number] += contracts[feed] * ActivityOf(feed, elapsed);
        }

        return loads;
    }

    [Fact]
    public async Task A_day_of_one_point_two_million_equity_options_is_shared_by_four_pairs_without_gap_imbalance_or_ping_pong()
    {
        listed.Count.ShouldBeGreaterThan(Underlyings);
        contracts.Values.Sum().ShouldBeInRange(1_100_000, 1_300_000);
        for (var ordinal = 0; ordinal < Feeders; ordinal++)
        {
            Start(ordinal);
        }

        var uncoveredSince = new Dictionary<InstrumentFeed, DateTimeOffset>();
        var longestGapAfterTheFirstMinute = TimeSpan.Zero;
        var uncoveredWhileOnlyOneMemberWasDown = 0;
        var uncoveredWhileTheClaimsDidNotAnswer = 0;
        var coveredAfterOneMinute = false;
        double[]? restingLoads = null;
        var membersDisagreedAtRest = 0;
        Dictionary<int, IReadOnlySet<InstrumentFeed>>? relayedWhenTheClaimsStopped = null;
        var relayedChangedWhileTheClaimsDidNotAnswer = false;

        for (var second = 1; second <= 23 * 60; second++)
        {
            var elapsed = TimeSpan.FromSeconds(second);
            switch (second)
            {
                case 8 * 60:
                    spiking = [.. claims.Owners.Where(owner => owner.Value == new FeederPair(0) && owner.Key.ExpiryDate is null)
                        .OrderByDescending(owner => contracts[owner.Key]).Take(12).Select(owner => owner.Key)];
                    break;
                case 15 * 60:
                    Stop(2);
                    Stop(3);
                    break;
                case 18 * 60:
                    Start(2);
                    Start(3);
                    break;
                case 19 * 60:
                    Stop(5);
                    break;
                case (19 * 60) + 30:
                    Start(5);
                    break;
                case 20 * 60:
                    claims.IsReachable = false;
                    relayedWhenTheClaimsStopped = Enumerable.Range(0, Feeders).Where(ordinal => feeders[ordinal] is not null)
                        .ToDictionary(ordinal => ordinal, ordinal => feeders[ordinal]!.Assigned.Current);
                    break;
                case 21 * 60:
                    claims.IsReachable = true;
                    break;
            }

            await RunUntilAsync(Open + elapsed);

            var relayed = Relayed();
            foreach (var feed in listed.Select(listing => listing.Feed))
            {
                if (relayed.Contains(feed))
                {
                    if (uncoveredSince.Remove(feed, out var since) && second > 60)
                    {
                        longestGapAfterTheFirstMinute = TimeSpan.FromTicks(Math.Max(longestGapAfterTheFirstMinute.Ticks, (clock.GetUtcNow() - since).Ticks));
                    }
                }
                else
                {
                    uncoveredSince.TryAdd(feed, clock.GetUtcNow());
                }
            }

            if (second == 60)
            {
                coveredAfterOneMinute = uncoveredSince.Count == 0;
            }

            if (second is > 19 * 60 and < (19 * 60) + 30)
            {
                uncoveredWhileOnlyOneMemberWasDown += uncoveredSince.Count;
            }

            if (second is > 20 * 60 and < 21 * 60)
            {
                uncoveredWhileTheClaimsDidNotAnswer += uncoveredSince.Count;
                relayedChangedWhileTheClaimsDidNotAnswer |= relayedWhenTheClaimsStopped!.Any(previous => !feeders[previous.Key]!.Assigned.Current.SetEquals(previous.Value));
            }

            if (second == 7 * 60)
            {
                restingLoads = LoadOfEachPair(elapsed);
                membersDisagreedAtRest = Enumerable.Range(0, Feeders / 2).Count(pair => !feeders[2 * pair]!.Assigned.Current.SetEquals(feeders[(2 * pair) + 1]!.Assigned.Current));
            }
        }

        coveredAfterOneMinute.ShouldBeTrue("every feed has a pair within the first minute");
        uncoveredSince.ShouldBeEmpty("every feed has a pair at the end of the day");
        var feedsOfALostPair = listed.Count / (Feeders / 2.0);
        var feedsTakenBackEachSecond = (Feeders - 2) * (TimeSpan.FromSeconds(1) / Rules.RoundInterval) * Rules.MostClaimsPerRound;
        var takingBackALostPair = TimeSpan.FromSeconds(Math.Ceiling(feedsOfALostPair / feedsTakenBackEachSecond));
        longestGapAfterTheFirstMinute.ShouldBeLessThanOrEqualTo(Rules.Lease + Rules.RenewalInterval + takingBackALostPair, "a lost pair is replaced once its lease ends");
        uncoveredWhileOnlyOneMemberWasDown.ShouldBe(0, "the partner of a lost member keeps relaying");
        uncoveredWhileTheClaimsDidNotAnswer.ShouldBe(0, "nothing stops being relayed while the claims do not answer");
        relayedChangedWhileTheClaimsDidNotAnswer.ShouldBeFalse("a feeder keeps exactly what it relays while the claims do not answer");
        membersDisagreedAtRest.ShouldBe(0, "both members of a pair relay the same feeds");
        (restingLoads!.Max() / restingLoads!.Average()).ShouldBeLessThanOrEqualTo(1.3, "the load is shared evenly at rest");
        spiking.Count.ShouldBe(12);
        foreach (var ordinal in new[] { 0, 1 })
        {
            var (rounds, overruns) = roundsInEarningsWindow[ordinal];
            ((double)overruns / rounds).ShouldBeLessThanOrEqualTo(0.05, $"feeder {ordinal} hands feeds over until its rounds fit again");
        }

        claims.MovesByFeed.Values.DefaultIfEmpty().Max().ShouldBeLessThanOrEqualTo(3, "a feed never ping-pongs between pairs");
    }

    private sealed class FixedCatalog(IReadOnlyList<ListedInstrumentFeed> listed) : IInstrumentFeedCatalog
    {
        public Task<IReadOnlyList<ListedInstrumentFeed>> ListAsync(CancellationToken cancellationToken) => Task.FromResult(listed);
    }
}
