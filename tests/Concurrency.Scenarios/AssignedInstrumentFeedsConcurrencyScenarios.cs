using MarketData.Entities;
using MarketData.UseCases.FeedSharing;
using Microsoft.Coyote.Specifications;

namespace Concurrency.Scenarios;

[ExploresConcurrencyOf(typeof(AssignedInstrumentFeeds))]
public static class AssignedInstrumentFeedsConcurrencyScenarios
{
    private static readonly InstrumentFeed Apple = new("AAPL");
    private static readonly InstrumentFeed Spy = new("SPY", new DateOnly(2026, 12, 19));

    public static async Task SourcesFollowingTheSharingLoopAlwaysReachTheLatestFeedsAndOnlyEverSeePublishedOnes()
    {
        var assigned = new AssignedInstrumentFeeds();
        HashSet<InstrumentFeed>[] published = [[Apple], [Apple, Spy], [Spy]];
        var sharingLoop = Task.Run(() =>
        {
            foreach (var feeds in published)
            {
                assigned.Replace(feeds);
            }

            assigned.Replace([Spy]);
        });

        var sources = Enumerable.Range(0, 2).Select(source => Task.Run(async () =>
        {
            var (seen, _, version) = assigned.Snapshot;
            while (!seen.SetEquals(published[^1]))
            {
                await assigned.ChangedAfter(version);
                (seen, _, version) = assigned.Snapshot;
                Specification.Assert(
                    seen.Count == 0 || published.Any(feeds => feeds.SetEquals(seen)),
                    $"A source saw feeds that were never assigned: {string.Join(", ", seen.Select(feed => feed.Key))}.");
            }
        }));

        await Task.WhenAll(sources.Append(sharingLoop));

        Specification.Assert(assigned.Current.SetEquals(published[^1]), "The feeds assigned last are not the ones the sources follow.");
    }
}
