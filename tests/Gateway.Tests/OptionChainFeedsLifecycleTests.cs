using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Gateway.OptionChainStreaming;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Microsoft.Extensions.Time.Testing;
using Pricing.Contracts;

namespace Gateway.Tests;

public sealed class OptionChainFeedsLifecycleTests
{
    private static readonly TimeSpan MinimumReconnectionDelay = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(10);

    private sealed class Watch
    {
        public Channel<OptionChainTheoreticalValuesUpdate> Updates { get; } = Channel.CreateUnbounded<OptionChainTheoreticalValuesUpdate>();

        public TaskCompletionSource Cancelled { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    private sealed class ControlledUpstream : IOptionChainUpstream
    {
        public ConcurrentQueue<(string Chain, Watch Watch)> Watches { get; } = new();

        public SemaphoreSlim WatchStarted { get; } = new(0);

        public async IAsyncEnumerable<OptionChainTheoreticalValuesUpdate> WatchTheoreticalValuesAsync(string optionChainKey, [EnumeratorCancellation] CancellationToken cancellationToken)
        {
            var watch = new Watch();
            cancellationToken.Register(() => watch.Cancelled.TrySetResult());
            Watches.Enqueue((optionChainKey, watch));
            WatchStarted.Release();
            await foreach (var update in watch.Updates.Reader.ReadAllAsync(cancellationToken))
            {
                yield return update;
            }
        }

        public Watch Latest => Watches.Last().Watch;
    }

    private static OptionChainTheoreticalValuesUpdate Update(long sequence) => new(
        "BTC",
        new DateOnly(2026, 12, 25),
        sequence,
        DateTimeOffset.UnixEpoch.AddSeconds(sequence),
        60_000,
        DateTimeOffset.UnixEpoch,
        1,
        false,
        false,
        OptionTheoreticalValueColumns.Of([
            new OptionTheoreticalValueLine(Guid.NewGuid(), OptionRightCode.Call, 60_000, 3_000, 0.5, 0.0001, 70, -90, 30,
                double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, double.NaN, 5, double.NaN, double.NaN, 0.5),
        ]),
        0.5,
        60_100);

    private sealed class ReconnectionClock : FakeTimeProvider
    {
        public SemaphoreSlim ReconnectionScheduled { get; } = new(0);

        public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
        {
            var timer = base.CreateTimer(callback, state, dueTime, period);
            ReconnectionScheduled.Release();
            return timer;
        }
    }

    private readonly ControlledUpstream upstream = new();
    private readonly ReconnectionClock time = new();
    private readonly OptionChainFeeds feeds;

    public OptionChainFeedsLifecycleTests() =>
        feeds = new OptionChainFeeds(
            upstream,
            Options.Create(new OptionChainFeedsOptions { MinimumReconnectionDelay = MinimumReconnectionDelay, MaximumReconnectionDelay = TimeSpan.FromMinutes(1) }),
            time,
            NullLogger<OptionChainFeeds>.Instance);

    private async Task WatchStartedAsync() => (await upstream.WatchStarted.WaitAsync(Patience, TestContext.Current.CancellationToken)).ShouldBeTrue();

    private async Task ReconnectionScheduledAsync() => (await time.ReconnectionScheduled.WaitAsync(Patience, TestContext.Current.CancellationToken)).ShouldBeTrue();

    private async Task NoWatchStartsAsync() => (await upstream.WatchStarted.WaitAsync(TimeSpan.FromMilliseconds(200), TestContext.Current.CancellationToken)).ShouldBeFalse();

    private static async Task<OptionChainBoard> NextAsync(IAsyncEnumerator<OptionChainBoard> subscriber)
    {
        (await subscriber.MoveNextAsync().AsTask().WaitAsync(Patience, TestContext.Current.CancellationToken)).ShouldBeTrue();
        return subscriber.Current;
    }

    [Fact]
    public async Task Traders_watching_one_chain_share_one_upstream_watch_which_stops_when_the_last_one_leaves()
    {
        using var firstLeaves = new CancellationTokenSource();
        using var secondLeaves = new CancellationTokenSource();
        await using var first = feeds.SubscribeAsync("BTC-2026-12-25", firstLeaves.Token).GetAsyncEnumerator(firstLeaves.Token);
        await using var second = feeds.SubscribeAsync("BTC-2026-12-25", secondLeaves.Token).GetAsyncEnumerator(secondLeaves.Token);
        var firstBoard = NextAsync(first);
        var secondBoard = NextAsync(second);
        await WatchStartedAsync();
        await upstream.Latest.Updates.Writer.WriteAsync(Update(1), TestContext.Current.CancellationToken);

        (await firstBoard).Sequence.ShouldBe(1);
        (await secondBoard).Sequence.ShouldBe(1);
        upstream.Watches.Count.ShouldBe(1);
        feeds.ActiveFeedCount.ShouldBe(1);

        var firstNext = first.MoveNextAsync().AsTask();
        await firstLeaves.CancelAsync();
        await Should.ThrowAsync<OperationCanceledException>(() => firstNext);
        await first.DisposeAsync();
        upstream.Latest.Cancelled.Task.IsCompleted.ShouldBeFalse();
        feeds.ActiveFeedCount.ShouldBe(1);

        var secondNext = second.MoveNextAsync().AsTask();
        await secondLeaves.CancelAsync();
        await Should.ThrowAsync<OperationCanceledException>(() => secondNext);
        await second.DisposeAsync();
        await upstream.Latest.Cancelled.Task.WaitAsync(Patience, TestContext.Current.CancellationToken);
        feeds.ActiveFeedCount.ShouldBe(0);
    }

    [Fact]
    public async Task A_trader_coming_back_to_a_closed_chain_opens_a_new_upstream_watch()
    {
        using (var leaves = new CancellationTokenSource())
        {
            await using var subscriber = feeds.SubscribeAsync("BTC-2026-12-25", leaves.Token).GetAsyncEnumerator(leaves.Token);
            var board = NextAsync(subscriber);
            await WatchStartedAsync();
            await upstream.Latest.Updates.Writer.WriteAsync(Update(1), TestContext.Current.CancellationToken);
            await board;
        }

        await upstream.Watches.Single().Watch.Cancelled.Task.WaitAsync(Patience, TestContext.Current.CancellationToken);
        feeds.ActiveFeedCount.ShouldBe(0);

        using var returns = new CancellationTokenSource();
        await using var again = feeds.SubscribeAsync("BTC-2026-12-25", returns.Token).GetAsyncEnumerator(returns.Token);
        var next = NextAsync(again);
        await WatchStartedAsync();
        await upstream.Latest.Updates.Writer.WriteAsync(Update(2), TestContext.Current.CancellationToken);

        (await next).Sequence.ShouldBe(2);
        upstream.Watches.Count.ShouldBe(2);
        var last = again.MoveNextAsync().AsTask();
        await returns.CancelAsync();
        await Should.ThrowAsync<OperationCanceledException>(() => last);
    }

    [Fact]
    public async Task An_interrupted_upstream_is_watched_again_after_a_delay_that_doubles_with_each_failure()
    {
        using var leaves = new CancellationTokenSource();
        await using var subscriber = feeds.SubscribeAsync("BTC-2026-12-25", leaves.Token).GetAsyncEnumerator(leaves.Token);
        var board = NextAsync(subscriber);
        await WatchStartedAsync();

        upstream.Latest.Updates.Writer.Complete(new InvalidOperationException("silo lost"));
        await ReconnectionScheduledAsync();
        time.Advance(MinimumReconnectionDelay * 0.99);
        await NoWatchStartsAsync();
        time.Advance(MinimumReconnectionDelay * 1.02);
        await WatchStartedAsync();

        upstream.Latest.Updates.Writer.Complete();
        await ReconnectionScheduledAsync();
        time.Advance(MinimumReconnectionDelay * 1.99);
        await NoWatchStartsAsync();
        time.Advance(MinimumReconnectionDelay * 2.02);
        await WatchStartedAsync();

        await upstream.Latest.Updates.Writer.WriteAsync(Update(3), TestContext.Current.CancellationToken);
        (await board).Sequence.ShouldBe(3);
        upstream.Latest.Updates.Writer.Complete();
        await ReconnectionScheduledAsync();
        time.Advance(MinimumReconnectionDelay * 0.99);
        await NoWatchStartsAsync();
        time.Advance(MinimumReconnectionDelay * 1.02);
        await WatchStartedAsync();
        var last = subscriber.MoveNextAsync().AsTask();
        await leaves.CancelAsync();
        await Should.ThrowAsync<OperationCanceledException>(() => last);
    }

    [Fact]
    public async Task A_trader_leaving_while_the_upstream_waits_to_reconnect_closes_the_feed_at_once()
    {
        using var leaves = new CancellationTokenSource();
        await using var subscriber = feeds.SubscribeAsync("BTC-2026-12-25", leaves.Token).GetAsyncEnumerator(leaves.Token);
        var next = subscriber.MoveNextAsync().AsTask();
        await WatchStartedAsync();
        upstream.Latest.Updates.Writer.Complete(new InvalidOperationException("silo lost"));
        await ReconnectionScheduledAsync();

        await leaves.CancelAsync();
        await Should.ThrowAsync<OperationCanceledException>(() => next);
        await subscriber.DisposeAsync().AsTask().WaitAsync(Patience, TestContext.Current.CancellationToken);

        feeds.ActiveFeedCount.ShouldBe(0);
        time.Advance(TimeSpan.FromMinutes(5));
        await NoWatchStartsAsync();
    }
}
