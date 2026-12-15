using System.Runtime.CompilerServices;
using System.Threading.Channels;
using MarketData.UseCases;

namespace MarketData.Adapters.Sources;

public static class RelayedUnderlyingsFollowing
{
    public static readonly TimeSpan HandOverOverlap = TimeSpan.FromSeconds(5);

    public static async IAsyncEnumerable<TQuote> FollowAsync<TQuote>(
        IRelayedUnderlyings relayed,
        Func<IRelayedUnderlyings, IReadOnlyList<string>> underlyingsOf,
        Func<IReadOnlyList<string>, CancellationToken, IAsyncEnumerable<TQuote>> streamFor,
        TimeProvider timeProvider,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var quotes = Channel.CreateBounded<TQuote>(new BoundedChannelOptions(4_096) { FullMode = BoundedChannelFullMode.Wait, SingleReader = true });
        using var stopFollowing = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var following = FollowEveryChangeAsync(relayed, underlyingsOf, streamFor, quotes.Writer, timeProvider, stopFollowing.Token);
        try
        {
            await foreach (var quote in quotes.Reader.ReadAllAsync(cancellationToken))
            {
                yield return quote;
            }
        }
        finally
        {
            await stopFollowing.CancelAsync();
            await following.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        }
    }

    private static async Task FollowEveryChangeAsync<TQuote>(
        IRelayedUnderlyings relayed,
        Func<IRelayedUnderlyings, IReadOnlyList<string>> underlyingsOf,
        Func<IReadOnlyList<string>, CancellationToken, IAsyncEnumerable<TQuote>> streamFor,
        ChannelWriter<TQuote> quotes,
        TimeProvider timeProvider,
        CancellationToken cancellationToken)
    {
        var version = relayed.Version;
        var followed = underlyingsOf(relayed);
        var current = Start(followed, streamFor, quotes, cancellationToken);
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                await relayed.ChangedAfter(version).WaitAsync(cancellationToken);
                version = relayed.Version;
                var next = underlyingsOf(relayed);
                if (next.SequenceEqual(followed, StringComparer.Ordinal))
                {
                    continue;
                }

                var previous = current;
                current = Start(next, streamFor, quotes, cancellationToken);
                followed = next;
                _ = StopAfterOverlapAsync(previous, timeProvider, cancellationToken);
            }
        }
        finally
        {
            await current.Stopping.CancelAsync();
            await current.Streaming.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
            current.Stopping.Dispose();
        }
    }

    private static (Task Streaming, CancellationTokenSource Stopping) Start<TQuote>(
        IReadOnlyList<string> underlyings,
        Func<IReadOnlyList<string>, CancellationToken, IAsyncEnumerable<TQuote>> streamFor,
        ChannelWriter<TQuote> quotes,
        CancellationToken cancellationToken)
    {
        var stopping = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        if (underlyings.Count == 0)
        {
            return (Task.CompletedTask, stopping);
        }

        return (Task.Run(() => PumpAsync(streamFor(underlyings, stopping.Token), quotes, stopping.Token), CancellationToken.None), stopping);
    }

    private static async Task PumpAsync<TQuote>(IAsyncEnumerable<TQuote> stream, ChannelWriter<TQuote> quotes, CancellationToken cancellationToken)
    {
        try
        {
            await foreach (var quote in stream.WithCancellation(cancellationToken))
            {
                await quotes.WriteAsync(quote, cancellationToken);
            }
        }
        catch (OperationCanceledException)
        {
            return;
        }
    }

    private static async Task WaitForTheOverlapAsync(TimeProvider timeProvider, CancellationToken cancellationToken)
    {
        try
        {
            await Task.Delay(HandOverOverlap, timeProvider, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            return;
        }
    }

    private static async Task StopAfterOverlapAsync((Task Streaming, CancellationTokenSource Stopping) generation, TimeProvider timeProvider, CancellationToken cancellationToken)
    {
        await WaitForTheOverlapAsync(timeProvider, cancellationToken);
        await generation.Stopping.CancelAsync();
        await generation.Streaming.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        generation.Stopping.Dispose();
    }
}
