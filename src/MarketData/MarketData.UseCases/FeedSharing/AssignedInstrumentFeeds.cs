using MarketData.Entities;

namespace MarketData.UseCases.FeedSharing;

public sealed class AssignedInstrumentFeeds
{
    private readonly object gate = new();
    private HashSet<InstrumentFeed> current = [];
    private HashSet<string> splitUnderlyings = [];
    private long version;
    private TaskCompletionSource changed = NewSignal();

    public IReadOnlySet<InstrumentFeed> Current
    {
        get
        {
            lock (gate)
            {
                return current;
            }
        }
    }

    public (IReadOnlySet<InstrumentFeed> Feeds, IReadOnlySet<string> SplitUnderlyings, long Version) Snapshot
    {
        get
        {
            lock (gate)
            {
                return (current, splitUnderlyings, version);
            }
        }
    }

    public Task ChangedAfter(long seenVersion)
    {
        lock (gate)
        {
            return seenVersion == version ? changed.Task : Task.CompletedTask;
        }
    }

    public void Replace(IEnumerable<InstrumentFeed> feeds, IEnumerable<string>? split = null)
    {
        var next = feeds.ToHashSet();
        var nextSplit = split?.ToHashSet(StringComparer.Ordinal);
        TaskCompletionSource signal;
        lock (gate)
        {
            if (current.SetEquals(next) && (nextSplit is null || splitUnderlyings.SetEquals(nextSplit)))
            {
                return;
            }

            current = next;
            splitUnderlyings = nextSplit ?? splitUnderlyings;
            version++;
            signal = changed;
            changed = NewSignal();
        }

        signal.TrySetResult();
    }

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
}
