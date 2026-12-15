using System.Runtime.CompilerServices;

namespace Gateway.OptionChainStreaming;

public sealed class OptionChainFeed
{
    private readonly object feedLock = new();
    private readonly List<TaskCompletionSource> waitingReaders = [];
    private OptionChainBoard? latestUpdate;

    private readonly TaskCompletionSource closed = new(TaskCreationOptions.RunContinuationsAsynchronously);

    private int SubscriberCount { get; set; }

    public OptionChainComposition? LatestComposition
    {
        get
        {
            lock (feedLock)
            {
                return latestUpdate?.Composition;
            }
        }
    }

    public bool IsClosing { get; private set; }

    public Task Closed => closed.Task;

    public CancellationTokenSource UpstreamCancellation { get; } = new();

    public Task? UpstreamRelay { get; set; }

    public void AddSubscriber()
    {
        lock (feedLock)
        {
            SubscriberCount++;
        }
    }

    public int RemoveSubscriber()
    {
        lock (feedLock)
        {
            return --SubscriberCount;
        }
    }

    public void StartClosing() => IsClosing = true;

    public void StopUpstreamRelay() => UpstreamCancellation.Cancel();

    public void MarkClosed() => closed.TrySetResult();

    public void PublishUpdate(OptionChainBoard update)
    {
        TaskCompletionSource[] readersToWake;
        lock (feedLock)
        {
            if (latestUpdate is { } current && current.Sequence >= update.Sequence && current.ValuedAtUnixMilliseconds >= update.ValuedAtUnixMilliseconds)
            {
                return;
            }

            latestUpdate = update;
            readersToWake = [.. waitingReaders];
            waitingReaders.Clear();
        }

        foreach (var reader in readersToWake)
        {
            reader.TrySetResult();
        }
    }

    public async IAsyncEnumerable<OptionChainBoard> ReadLatestUpdatesAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        OptionChainBoard? lastDelivered = null;
        while (!cancellationToken.IsCancellationRequested)
        {
            OptionChainBoard? candidate;
            TaskCompletionSource? nextUpdate = null;
            lock (feedLock)
            {
                candidate = latestUpdate;
                if (candidate is null || ReferenceEquals(candidate, lastDelivered))
                {
                    nextUpdate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                    waitingReaders.Add(nextUpdate);
                }
            }

            if (nextUpdate is null)
            {
                lastDelivered = candidate;
                yield return candidate!;
                continue;
            }

            await WaitForNextUpdateAsync(nextUpdate, cancellationToken);
        }
    }

    private async Task WaitForNextUpdateAsync(TaskCompletionSource nextUpdate, CancellationToken cancellationToken)
    {
        var cancellation = cancellationToken.Register(static (reader, token) => ((TaskCompletionSource)reader!).TrySetCanceled(token), nextUpdate);
        try
        {
            await nextUpdate.Task;
        }
        finally
        {
            cancellation.Unregister();
            lock (feedLock)
            {
                waitingReaders.Remove(nextUpdate);
            }
        }
    }
}
