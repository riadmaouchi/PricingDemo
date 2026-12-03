using System.Runtime.CompilerServices;
using Gateway.OptionChainStreaming;
using Microsoft.Coyote.Specifications;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Pricing.Contracts;

namespace Concurrency.Scenarios;

[ExploresConcurrencyOf(typeof(OptionChainFeeds), typeof(OptionChainFeed))]
public static class OptionChainFeedsConcurrencyScenarios
{
    private const string ChainKey = "BTC|2026-12-25";

    public static async Task TradersJoiningAndLeavingShareOneUpstreamReleasedByTheLastOne()
    {
        var upstream = new ScriptedUpstream();
        var clock = new FakeTimeProvider();
        var feeds = new OptionChainFeeds(
            upstream,
            Options.Create(new OptionChainFeedsOptions { MinimumReconnectionDelay = TimeSpan.FromMilliseconds(1), MaximumReconnectionDelay = TimeSpan.FromMilliseconds(5) }),
            clock,
            NullLogger<OptionChainFeeds>.Instance);
        var reconnectionClock = Task.Run(async () =>
        {
            for (var tick = 0; tick < 3; tick++)
            {
                clock.Advance(TimeSpan.FromMilliseconds(5));
                await Task.Yield();
            }
        });

        var traders = Enumerable.Range(0, 3).Select(_ => Task.Run(async () =>
        {
            using var leave = new CancellationTokenSource();
            try
            {
                await foreach (var update in feeds.SubscribeAsync(ChainKey, leave.Token))
                {
                    Specification.Assert(update.Sequence >= 1, "Trader received an update that was never published.");
                    await leave.CancelAsync();
                }
            }
            catch (OperationCanceledException)
            {
            }
        }));

        await Task.WhenAll(traders);
        await reconnectionClock;

        Specification.Assert(feeds.ActiveFeedCount == 0, $"{feeds.ActiveFeedCount} feeds are still open after every trader left.");
        Specification.Assert(upstream.MaximumConcurrentWatches <= 1, $"{upstream.MaximumConcurrentWatches} upstream watches were open at once.");
    }

    public static async Task TradersReadingWhileUpdatesArePublishedEndOnTheLatestAndNeverGoBack()
    {
        const long latestSequence = 3;
        var feed = new OptionChainFeed();
        var publisher = Task.Run(() =>
        {
            feed.PublishUpdate(BoardOf(1));
            feed.PublishUpdate(BoardOf(2));
            feed.PublishUpdate(BoardOf(2));
            feed.PublishUpdate(BoardOf(latestSequence));
            feed.PublishUpdate(BoardOf(1));
        });
        var traders = Enumerable.Range(0, 2).Select(_ => Task.Run(async () =>
        {
            using var leave = new CancellationTokenSource();
            long lastSeen = 0;
            await foreach (var board in feed.ReadLatestUpdatesAsync(leave.Token))
            {
                Specification.Assert(board.Sequence > lastSeen, $"Trader went back from sequence {lastSeen} to {board.Sequence}.");
                lastSeen = board.Sequence;
                if (lastSeen == latestSequence)
                {
                    break;
                }
            }

            return lastSeen;
        })).ToArray();

        await publisher;
        var lastSeenByTrader = await Task.WhenAll(traders.AsEnumerable());

        Specification.Assert(lastSeenByTrader.All(lastSeen => lastSeen == latestSequence), "A trader stopped before the latest update.");
        Specification.Assert(feed.LatestComposition is not null, "The feed forgot the latest board.");
    }

    private static OptionChainBoard BoardOf(long sequence) =>
        new("BTC", "2026-12-25", sequence, sequence, 60_000, sequence, 1, 0.55, 60_100, false, false, new OptionChainComposition(["call-60000"], [true], [60_000]), [[sequence]]);

    private sealed class ScriptedUpstream : IOptionChainUpstream
    {
        private int concurrentWatches;
        private int maximumConcurrentWatches;

        public int MaximumConcurrentWatches => Volatile.Read(ref maximumConcurrentWatches);

        public async IAsyncEnumerable<OptionChainTheoreticalValuesUpdate> WatchTheoreticalValuesAsync(
            string optionChainKey,
            [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            var current = Interlocked.Increment(ref concurrentWatches);
            RaiseMaximumTo(ref maximumConcurrentWatches, current);
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                yield return new OptionChainTheoreticalValuesUpdate("BTC", new DateOnly(2026, 12, 25), 1, DateTimeOffset.UnixEpoch, 60_000, DateTimeOffset.UnixEpoch, 1, false, false, OptionTheoreticalValueColumns.Of([]), 0.55, 60_100);
                await Task.Yield();
            }
            finally
            {
                Interlocked.Decrement(ref concurrentWatches);
            }
        }

        private static void RaiseMaximumTo(ref int target, int candidate)
        {
            var observed = Volatile.Read(ref target);
            while (candidate > observed)
            {
                var previous = Interlocked.CompareExchange(ref target, candidate, observed);
                if (previous == observed)
                {
                    return;
                }

                observed = previous;
            }
        }
    }
}
