using System.Runtime.CompilerServices;
using MarketData.Adapters.Sources;
using MarketData.UseCases;
using Microsoft.Extensions.Time.Testing;

namespace MarketData.Feeder.Tests;

public sealed class RelayedUnderlyingsFollowingTests
{
    private readonly FakeTimeProvider clock = new();
    private readonly SwitchableUnderlyings relayed = new(["AAPL"]);
    private readonly List<string> started = [];
    private readonly List<string> stopped = [];
    private readonly object gate = new();

    private async IAsyncEnumerable<string> StreamOf(IReadOnlyList<string> underlyings, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var name = string.Join("+", underlyings);
        lock (gate)
        {
            started.Add(name);
        }

        try
        {
            yield return name;
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
        finally
        {
            lock (gate)
            {
                stopped.Add(name);
            }
        }
    }

    private async Task WaitUntilAsync(Func<bool> condition)
    {
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        patience.CancelAfter(TimeSpan.FromSeconds(10));
        while (true)
        {
            lock (gate)
            {
                if (condition())
                {
                    return;
                }
            }

            await Task.Delay(TimeSpan.FromMilliseconds(5), patience.Token);
        }
    }

    [Fact]
    public async Task A_new_list_of_underlyings_is_streamed_before_the_previous_one_stops_after_the_overlap()
    {
        using var leave = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var quotes = RelayedUnderlyingsFollowing.FollowAsync(relayed, source => source.OptionUnderlyings, StreamOf, clock, leave.Token).GetAsyncEnumerator(leave.Token);
        (await quotes.MoveNextAsync()).ShouldBeTrue();
        quotes.Current.ShouldBe("AAPL");

        relayed.Switch(["AAPL", "MSFT"]);
        (await quotes.MoveNextAsync()).ShouldBeTrue();

        quotes.Current.ShouldBe("AAPL+MSFT");
        lock (gate)
        {
            stopped.ShouldBeEmpty();
        }

        await WaitUntilAsync(() =>
        {
            clock.Advance(RelayedUnderlyingsFollowing.HandOverOverlap);
            lock (gate)
            {
                return stopped.Contains("AAPL");
            }
        });
        await leave.CancelAsync();
        await quotes.DisposeAsync();
        started.ShouldBe(["AAPL", "AAPL+MSFT"]);
    }

    [Fact]
    public async Task The_same_list_published_again_reconnects_nothing()
    {
        using var leave = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var quotes = RelayedUnderlyingsFollowing.FollowAsync(relayed, source => source.OptionUnderlyings, StreamOf, clock, leave.Token).GetAsyncEnumerator(leave.Token);
        (await quotes.MoveNextAsync()).ShouldBeTrue();

        relayed.Switch(["AAPL"]);
        relayed.Switch(["AAPL", "TSLA"]);
        (await quotes.MoveNextAsync()).ShouldBeTrue();

        quotes.Current.ShouldBe("AAPL+TSLA");
        await leave.CancelAsync();
        await quotes.DisposeAsync();
        started.ShouldBe(["AAPL", "AAPL+TSLA"]);
    }

    [Fact(Timeout = 10_000)]
    public async Task No_feed_assigned_yet_opens_no_stream_and_a_source_that_never_yields_blocks_nobody()
    {
        var empty = new SwitchableUnderlyings([]);
        using var leave = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
        var quotes = RelayedUnderlyingsFollowing.FollowAsync(empty, source => source.OptionUnderlyings, SpinningWithoutYielding, clock, leave.Token).GetAsyncEnumerator(leave.Token);

        var firstQuote = quotes.MoveNextAsync().AsTask();
        empty.Switch(["AAPL"]);
        await WaitUntilAsync(() => started.Contains("AAPL"));

        firstQuote.IsCompleted.ShouldBeFalse();
        started.ShouldBe(["AAPL"]);
        await leave.CancelAsync();
        await Should.ThrowAsync<OperationCanceledException>(firstQuote);
        await quotes.DisposeAsync();
    }

    private IAsyncEnumerable<string> SpinningWithoutYielding(IReadOnlyList<string> underlyings, CancellationToken cancellationToken)
    {
        lock (gate)
        {
            started.Add(string.Join("+", underlyings));
        }

        return SpinAsync(cancellationToken);
    }

    private static async IAsyncEnumerable<string> SpinAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        while (!cancellationToken.IsCancellationRequested)
        {
            await Task.CompletedTask;
        }

        yield break;
    }

    private sealed class SwitchableUnderlyings(IReadOnlyList<string> initial) : IRelayedUnderlyings
    {
        private readonly object gate = new();
        private IReadOnlyList<string> current = initial;
        private long version;
        private TaskCompletionSource changed = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public long Version
        {
            get
            {
                lock (gate)
                {
                    return version;
                }
            }
        }

        public IReadOnlyList<string> OptionUnderlyings
        {
            get
            {
                lock (gate)
                {
                    return current;
                }
            }
        }

        public IReadOnlyList<string> SpotUnderlyings => OptionUnderlyings;

        public bool RelaysChain(string underlyingSymbol, DateOnly expiryDate) => true;

        public Task ChangedAfter(long seenVersion)
        {
            lock (gate)
            {
                return seenVersion == version ? changed.Task : Task.CompletedTask;
            }
        }

        public void Switch(IReadOnlyList<string> next)
        {
            TaskCompletionSource signal;
            lock (gate)
            {
                current = next;
                version++;
                signal = changed;
                changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            }

            signal.TrySetResult();
        }
    }
}
