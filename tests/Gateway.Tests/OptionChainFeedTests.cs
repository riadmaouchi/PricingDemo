using Gateway.OptionChainStreaming;

namespace Gateway.Tests;

public sealed class OptionChainFeedTests
{
    private static OptionChainBoard Board(long sequence, long valuedAt) =>
        new("BTC", "2026-12-25", sequence, valuedAt, 60_000, valuedAt, 1, 0.55, 60_100, false, false, new OptionChainComposition(["call-60000"], [true], [60_000]), [[sequence]]);

    private static async Task<OptionChainBoard> LatestOf(OptionChainFeed feed)
    {
        await foreach (var board in feed.ReadLatestUpdatesAsync(TestContext.Current.CancellationToken))
        {
            return board;
        }

        throw new InvalidOperationException("The feed ended without a board.");
    }

    [Theory]
    [InlineData(9, 1_000)]
    [InlineData(10, 900)]
    [InlineData(10, 1_000)]
    [InlineData(9, 900)]
    public async Task A_board_that_brings_nothing_newer_never_replaces_the_one_traders_see(long sequence, long valuedAt)
    {
        var feed = new OptionChainFeed();
        var seen = Board(10, 1_000);
        feed.PublishUpdate(seen);

        feed.PublishUpdate(Board(sequence, valuedAt));

        (await LatestOf(feed)).ShouldBeSameAs(seen);
    }

    [Theory]
    [InlineData(11, 1_000)]
    [InlineData(1, 1_001)]
    [InlineData(11, 900)]
    public async Task A_later_board_replaces_it_and_so_does_one_valued_later_by_an_engine_that_counts_again_from_one(long sequence, long valuedAt)
    {
        var feed = new OptionChainFeed();
        feed.PublishUpdate(Board(10, 1_000));
        var later = Board(sequence, valuedAt);

        feed.PublishUpdate(later);

        (await LatestOf(feed)).ShouldBeSameAs(later);
    }
}
