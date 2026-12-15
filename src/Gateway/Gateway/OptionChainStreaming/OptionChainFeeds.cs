using System.Runtime.CompilerServices;
using Microsoft.Extensions.Options;

namespace Gateway.OptionChainStreaming;

public sealed partial class OptionChainFeeds(
    IOptionChainUpstream upstream,
    IOptions<OptionChainFeedsOptions> options,
    TimeProvider timeProvider,
    ILogger<OptionChainFeeds> logger)
{
    private readonly object feedsLock = new();
    private readonly Dictionary<string, OptionChainFeed> feedsByChain = [with(StringComparer.Ordinal)];

    public int ActiveFeedCount
    {
        get
        {
            lock (feedsLock)
            {
                return feedsByChain.Count;
            }
        }
    }

    public async IAsyncEnumerable<OptionChainBoard> SubscribeAsync(
        string optionChainKey,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var feed = await JoinFeedAsync(optionChainKey);
        try
        {
            await foreach (var update in feed.ReadLatestUpdatesAsync(cancellationToken))
            {
                yield return update;
            }
        }
        finally
        {
            await LeaveFeedAsync(optionChainKey, feed);
        }
    }

    private async Task<OptionChainFeed> JoinFeedAsync(string optionChainKey)
    {
        while (true)
        {
            Task previousFeedClosed;
            lock (feedsLock)
            {
                if (!feedsByChain.TryGetValue(optionChainKey, out var feed))
                {
                    feed = new OptionChainFeed();
                    feedsByChain[optionChainKey] = feed;
                    feed.UpstreamRelay = RelayUpstreamWithReconnectionAsync(optionChainKey, feed, feed.UpstreamCancellation.Token);
                }

                if (!feed.IsClosing)
                {
                    feed.AddSubscriber();
                    return feed;
                }

                previousFeedClosed = feed.Closed;
            }

            await previousFeedClosed;
        }
    }

    private async Task LeaveFeedAsync(string optionChainKey, OptionChainFeed feed)
    {
        lock (feedsLock)
        {
            if (feed.RemoveSubscriber() > 0)
            {
                return;
            }

            feed.StartClosing();
        }

        feed.StopUpstreamRelay();
        if (feed.UpstreamRelay is { } relay)
        {
            await WaitForUpstreamRelayToStopAsync(relay);
        }

        lock (feedsLock)
        {
            feedsByChain.Remove(optionChainKey);
        }

        feed.UpstreamCancellation.Dispose();
        feed.MarkClosed();
    }

    private async Task RelayUpstreamWithReconnectionAsync(string optionChainKey, OptionChainFeed feed, CancellationToken cancellationToken)
    {
        await Task.Yield();
        var consecutiveFailures = 0;
        while (!cancellationToken.IsCancellationRequested)
        {
            try
            {
                await foreach (var update in upstream.WatchTheoreticalValuesAsync(optionChainKey, cancellationToken))
                {
                    feed.PublishUpdate(update.ToBoard(feed.LatestComposition));
                    consecutiveFailures = 0;
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                LogUpstreamInterrupted(exception, optionChainKey);
            }

            consecutiveFailures++;
            await WaitBeforeReconnectingAsync(ComputeJitteredReconnectionDelay(consecutiveFailures), cancellationToken);
        }
    }

    private static async Task WaitForUpstreamRelayToStopAsync(Task relay)
    {
        try
        {
            await relay;
        }
        catch (OperationCanceledException)
        {
            return;
        }
    }

    private async Task WaitBeforeReconnectingAsync(TimeSpan delay, CancellationToken cancellationToken)
    {
        var reconnectionDue = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var timer = timeProvider.CreateTimer(static due => ((TaskCompletionSource)due!).TrySetResult(), reconnectionDue, delay, Timeout.InfiniteTimeSpan);
        var cancellation = cancellationToken.Register(static due => ((TaskCompletionSource)due!).TrySetResult(), reconnectionDue);
        try
        {
            await reconnectionDue.Task;
        }
        finally
        {
            cancellation.Unregister();
        }
    }

    private TimeSpan ComputeJitteredReconnectionDelay(int consecutiveFailures)
    {
        var settings = options.Value;
        var exponentialDelay = settings.MinimumReconnectionDelay * Math.Pow(2, Math.Min(consecutiveFailures, 10));
        var cappedDelay = exponentialDelay < settings.MaximumReconnectionDelay ? exponentialDelay : settings.MaximumReconnectionDelay;
        return cappedDelay * (0.5 + Random.Shared.NextDouble() * 0.5);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Theoretical values stream of {OptionChainKey} interrupted, reconnecting")]
    private partial void LogUpstreamInterrupted(Exception exception, string optionChainKey);
}
