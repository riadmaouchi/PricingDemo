using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;
using Quoting.Contracts;
using Quoting.Entities;

namespace Quoting.Grains;

public sealed partial class DeskRequests
{
    private readonly FollowedRequests followed = new();
    private readonly HashSet<Guid> requestsToReload;
    private readonly HashSet<Guid> requestsBeingPulled = [];
    private readonly IGrainFactory grains;
    private readonly QuotingDesk desk;
    private readonly Func<Task> persistAsync;
    private readonly TimeProvider timeProvider;
    private readonly ILogger logger;
    private long sequence;
    private TaskCompletionSource changed = NewSignal();

    public DeskRequests(IEnumerable<Guid> followedBefore, QuotingDesk desk, IGrainFactory grains, Func<Task> persistAsync, TimeProvider timeProvider, ILogger logger)
    {
        requestsToReload = [.. followedBefore];
        this.desk = desk;
        this.grains = grains;
        this.persistAsync = persistAsync;
        this.timeProvider = timeProvider;
        this.logger = logger;
        followed.FollowDeskHalt(desk.IsHalted);
    }

    private enum PullOutcome
    {
        Pulled,
        Forgotten,
        Failed,
    }

    public bool AwaitsReload => requestsToReload.Count > 0;

    public IEnumerable<Guid> RequestIds => followed.RequestIds.Union(requestsToReload);

    public int OpenStreamsOf(string clientId) => followed.OpenStreamsOf(clientId, timeProvider.GetUtcNow());

    public async Task RecordAsync(QuoteStreamView view, TimeSpan settledRetention)
    {
        var isNew = followed.Record(view, timeProvider.GetUtcNow());
        PullAgainWhileHalted(view);
        var forgotten = followed.ForgetSettledBefore(timeProvider.GetUtcNow() - settledRetention);
        Announce();
        if (isNew || forgotten)
        {
            await persistAsync();
        }
    }

    public async Task ReloadAsync()
    {
        if (requestsToReload.Count == 0)
        {
            return;
        }

        foreach (var requestId in requestsToReload.ToArray())
        {
            try
            {
                if (!followed.Follows(requestId))
                {
                    var view = await grains.GetGrain<IQuoteStreamGrain>(requestId).DescribeAsync();
                    followed.Record(view, timeProvider.GetUtcNow());
                    PullAgainWhileHalted(view);
                }

                requestsToReload.Remove(requestId);
            }
            catch (QuoteStreamUnavailableException)
            {
                requestsToReload.Remove(requestId);
                LogFollowedRequestMissing(requestId);
            }
            catch (Exception unread) when (unread is not OperationCanceledException)
            {
                LogFollowedRequestUnread(unread, requestId);
            }
        }

        Announce();
    }

    public async Task RefreshOverdueAsync(TimeSpan grace)
    {
        var overdue = followed.OverdueAt(timeProvider.GetUtcNow(), grace);
        foreach (var requestId in overdue)
        {
            try
            {
                var view = await grains.GetGrain<IQuoteStreamGrain>(requestId).DescribeAsync();
                followed.Record(view, timeProvider.GetUtcNow());
                LogOverdueRequestRefreshed(requestId, view.Status);
            }
            catch (QuoteStreamUnavailableException)
            {
                followed.Forget(requestId);
                LogFollowedRequestMissing(requestId);
            }
        }

        if (overdue.Length > 0)
        {
            Announce();
            await persistAsync();
        }
    }

    public void FollowDeskHalt()
    {
        if (followed.FollowDeskHalt(desk.IsHalted))
        {
            Announce();
        }
    }

    public async Task<int> PullAllAsync(string decidedBy, TimeSpan answerDelay)
    {
        var pulls = followed.StreamingRequests().Select(requestId => PullOrForgetAsync(requestId, decidedBy)).ToArray();
        var answered = ForgetMissingRequestsOnceAnsweredAsync(pulls);
        try
        {
            await answered.WaitAsync(answerDelay, timeProvider);
        }
        catch (TimeoutException) when (!answered.IsCompleted)
        {
            LogPullsUnanswered(pulls.Count(pull => !pull.IsCompleted));
        }

        return pulls.Count(pull => pull is { IsCompletedSuccessfully: true, Result: PullOutcome.Pulled });
    }

    public async Task PullWhatStillStreamsWhileHaltedAsync()
    {
        if (desk.Halt is { } halt)
        {
            var unanswered = followed.StreamingRequests().Except(requestsBeingPulled).ToArray();
            await ForgetMissingRequestsOnceAnsweredAsync([.. unanswered.Select(requestId => PullOrForgetAsync(requestId, halt.DecidedBy))]);
        }
    }

    public async IAsyncEnumerable<IReadOnlyList<QuoteStreamView>> WatchAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        long delivered = -1;
        while (!cancellationToken.IsCancellationRequested)
        {
            var signal = changed.Task;
            if (sequence != delivered)
            {
                delivered = sequence;
                yield return followed.Views.OrderByDescending(view => view.ExpiresAt).ToArray();
                continue;
            }

            await signal.WaitAsync(cancellationToken);
        }
    }

    public async IAsyncEnumerable<BlotterChanges> WatchChangesAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        long delivered = -1;
        Dictionary<Guid, QuoteStreamView>? seen = null;
        while (!cancellationToken.IsCancellationRequested)
        {
            var signal = changed.Task;
            if (sequence != delivered)
            {
                delivered = sequence;
                var changes = followed.ChangesSince(seen);
                seen = followed.Snapshot();
                if (changes.IsSnapshot || changes.Changed.Length > 0 || changes.Removed.Length > 0)
                {
                    yield return changes;
                }

                continue;
            }

            await signal.WaitAsync(cancellationToken);
        }
    }

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    private void Announce()
    {
        sequence++;
        var signal = changed;
        changed = NewSignal();
        signal.TrySetResult();
    }

    private async Task ForgetMissingRequestsOnceAnsweredAsync(IReadOnlyCollection<Task<PullOutcome>> pulls)
    {
        var outcomes = await Task.WhenAll(pulls);
        if (outcomes.Contains(PullOutcome.Forgotten))
        {
            Announce();
            await persistAsync();
        }
    }

    private void PullAgainWhileHalted(QuoteStreamView view)
    {
        if (desk.Halt is { } halt && view.Status == FollowedRequests.StreamingStatus)
        {
            _ = PullOrForgetAsync(view.RequestId, halt.DecidedBy);
        }
    }

    private async Task<PullOutcome> PullOrForgetAsync(Guid requestId, string decidedBy)
    {
        requestsBeingPulled.Add(requestId);
        try
        {
            await grains.GetGrain<IQuoteStreamGrain>(requestId).PullAsync(decidedBy);
            return PullOutcome.Pulled;
        }
        catch (QuoteStreamUnavailableException)
        {
            followed.Forget(requestId);
            LogFollowedRequestMissing(requestId);
            return PullOutcome.Forgotten;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogPullFailed(exception, requestId);
            return PullOutcome.Failed;
        }
        finally
        {
            requestsBeingPulled.Remove(requestId);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Request {RequestId} was still shown open after its expiry; refreshed from the request: {Status}")]
    private partial void LogOverdueRequestRefreshed(Guid requestId, string status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The desk is halted; {Unanswered} requests have not answered their pull yet and are pulled again until they do")]
    private partial void LogPullsUnanswered(int unanswered);

    [LoggerMessage(Level = LogLevel.Error, Message = "Request {RequestId} could not be pulled while the desk is halted; it is pulled again when it reports itself streaming")]
    private partial void LogPullFailed(Exception exception, Guid requestId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Followed request {RequestId} could not be read back")]
    private partial void LogFollowedRequestMissing(Guid requestId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Followed request {RequestId} could not be read again; the desk keeps it and reads it later")]
    private partial void LogFollowedRequestUnread(Exception exception, Guid requestId);
}
