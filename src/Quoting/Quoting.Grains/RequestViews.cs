using System.Runtime.CompilerServices;
using Quoting.Contracts;
using Quoting.Entities;

namespace Quoting.Grains;

public sealed class RequestViews(IGrainFactory grains)
{
    private long sequence;
    private long recordedSequence;
    private Task blotterRecording = Task.CompletedTask;
    private TaskCompletionSource changed = NewSignal();

    public QuoteStreamView? Latest { get; private set; }

    public QuoteStreamStatus? ShownStatus { get; private set; }

    public bool IsAheadOfTheBlotter => recordedSequence < sequence;

    public void Show(QuoteStreamView view, QuoteStreamStatus status)
    {
        Latest = view;
        ShownStatus = status;
        sequence++;
        var signal = changed;
        changed = NewSignal();
        signal.TrySetResult();
    }

    public async IAsyncEnumerable<QuoteStreamView> WatchUntilClosedAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        long delivered = 0;
        var closingViewDelivered = false;
        while (!closingViewDelivered && !cancellationToken.IsCancellationRequested)
        {
            var signal = changed.Task;
            if (Latest is { } view && sequence > delivered)
            {
                delivered = sequence;
                closingViewDelivered = ShownStatus is not (QuoteStreamStatus.Streaming or QuoteStreamStatus.Pulled);
                yield return view;
                continue;
            }

            await signal.WaitAsync(cancellationToken);
        }
    }

    public Task RecordOnTheBlotterAsync()
    {
        if (blotterRecording.IsCompleted)
        {
            blotterRecording = RecordUntilTheBlotterHasTheLatestAsync();
        }

        return blotterRecording;
    }

    private async Task RecordUntilTheBlotterHasTheLatestAsync()
    {
        while (IsAheadOfTheBlotter)
        {
            var sequenceSent = sequence;
            await grains.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk).RecordAsync(Latest!);
            recordedSequence = sequenceSent;
        }
    }

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
}
