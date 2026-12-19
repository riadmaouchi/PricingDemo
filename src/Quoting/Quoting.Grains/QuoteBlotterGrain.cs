using System.Runtime.CompilerServices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Orleans.Concurrency;
using Pricing.Contracts;
using Quoting.Contracts;
using Quoting.Entities;

namespace Quoting.Grains;

[Reentrant]
public sealed partial class QuoteBlotterGrain(
    [PersistentState("desk", QuotingStorage.Name)] IPersistentState<QuotingDeskRecord> record,
    [FromKeyedServices(MarketClock.Key)] TimeProvider timeProvider,
    IOptions<QuotingGrainOptions> options,
    ILogger<QuoteBlotterGrain> logger) : Grain, IQuoteBlotterGrain
{
    private const string StreamingStatus = "Streaming";
    private const string PulledStatus = "Pulled";

    public static readonly TimeSpan SettledStreamRetention = TimeSpan.FromMinutes(5);

    private readonly Dictionary<Guid, (QuoteStreamView View, DateTimeOffset RecordedAt)> views = [];
    private QuotingDesk desk = new();
    private DeskExposure exposure = new();
    private long sequence;
    private TaskCompletionSource changed = NewSignal();

    public override Task OnActivateAsync(CancellationToken cancellationToken)
    {
        desk = new QuotingDesk(record.State.HaltOrNone());
        exposure = new DeskExposure(record.State.HeldGreeks.Select(QuoteStreamMapping.ToEntity));
        if (record.State.FollowedRequests.Count > 0)
        {
            this.RegisterGrainTimer(ReloadFollowedRequestsAsync, TimeSpan.Zero, Timeout.InfiniteTimeSpan);
        }

        var overdueCheck = options.Value.OverdueRequestCheckInterval;
        this.RegisterGrainTimer(RefreshOverdueRequestsAsync, overdueCheck, overdueCheck);
        return Task.CompletedTask;
    }

    public async Task RecordAsync(QuoteStreamView view)
    {
        var isNew = !views.ContainsKey(view.RequestId);
        views[view.RequestId] = (view, timeProvider.GetUtcNow());
        PullAgainWhileHalted(view);
        var forgotten = ForgetSettledStreamsBefore(timeProvider.GetUtcNow() - SettledStreamRetention);
        Announce();
        if (isNew || forgotten)
        {
            await PersistAsync();
        }
    }

    private void Announce()
    {
        sequence++;
        var signal = changed;
        changed = NewSignal();
        signal.TrySetResult();
    }

    private async Task ReloadFollowedRequestsAsync(CancellationToken cancellationToken)
    {
        foreach (var requestId in record.State.FollowedRequests.Where(requestId => !views.ContainsKey(requestId)).ToArray())
        {
            try
            {
                var view = await GrainFactory.GetGrain<IQuoteStreamGrain>(requestId).DescribeAsync();
                views[requestId] = (view, timeProvider.GetUtcNow());
                PullAgainWhileHalted(view);
            }
            catch (QuoteStreamUnavailableException)
            {
                LogFollowedRequestMissing(requestId);
            }
        }

        Announce();
    }

    private async Task RefreshOverdueRequestsAsync(CancellationToken cancellationToken)
    {
        var overdueBefore = timeProvider.GetUtcNow() - options.Value.OverdueRequestGrace;
        var overdue = views.Values.Where(entry => IsOpen(entry.View) && entry.View.ExpiresAt < overdueBefore).Select(entry => entry.View.RequestId).ToArray();
        foreach (var requestId in overdue)
        {
            try
            {
                var view = await GrainFactory.GetGrain<IQuoteStreamGrain>(requestId).DescribeAsync();
                views[requestId] = (view, timeProvider.GetUtcNow());
                LogOverdueRequestRefreshed(requestId, view.Status);
            }
            catch (QuoteStreamUnavailableException)
            {
                views.Remove(requestId);
                LogFollowedRequestMissing(requestId);
            }
        }

        if (overdue.Length > 0)
        {
            Announce();
            await PersistAsync();
        }
    }

    private async Task PersistAsync()
    {
        record.State.FollowedRequests = [.. views.Keys];
        record.State.HaltedAt = desk.Halt?.At;
        record.State.HaltedBy = desk.Halt?.DecidedBy;
        record.State.HaltReason = desk.Halt?.Reason;
        record.State.HeldGreeks = [.. exposure.HeldChains().Select(QuoteStreamMapping.ToContract)];
        await record.WriteStateAsync();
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
                yield return views.Values.Select(entry => entry.View).OrderByDescending(view => view.ExpiresAt).ToArray();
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
                var changes = BlotterChangesSince(seen);
                seen = views.ToDictionary(entry => entry.Key, entry => entry.Value.View);
                if (changes.IsSnapshot || changes.Changed.Length > 0 || changes.Removed.Length > 0)
                {
                    yield return changes;
                }

                continue;
            }

            await signal.WaitAsync(cancellationToken);
        }
    }

    private BlotterChanges BlotterChangesSince(Dictionary<Guid, QuoteStreamView>? seen) =>
        seen is null
            ? new BlotterChanges(true, [.. views.Values.Select(entry => entry.View)], [])
            : new BlotterChanges(
                false,
                [.. views.Where(entry => !seen.TryGetValue(entry.Key, out var previous) || !ReferenceEquals(previous, entry.Value.View)).Select(entry => entry.Value.View)],
                [.. seen.Keys.Where(requestId => !views.ContainsKey(requestId))]);

    public Task<string?> AdmitAsync(string clientId, decimal quantity)
    {
        var now = timeProvider.GetUtcNow();
        var openStreamsOfTheClient = views.Values.Count(entry => entry.View.ClientId == clientId && IsOpen(entry.View) && entry.View.ExpiresAt > now);
        return Task.FromResult(options.Value.RiskLimits.RefusalOfRequest(quantity, openStreamsOfTheClient, desk.IsHalted)?.ToString());
    }

    public async Task<int> HaltQuotingAsync(string reason, string decidedBy)
    {
        if (desk.HaltQuoting(timeProvider.GetUtcNow(), decidedBy, reason))
        {
            LogHalted(decidedBy, reason);
            await PersistAsync();
        }

        var streaming = views.Values.Where(entry => entry.View.Status == StreamingStatus).Select(entry => entry.View.RequestId).ToArray();
        var pulls = await Task.WhenAll(streaming.Select(requestId => PullOrForgetAsync(requestId, desk.Halt?.DecidedBy ?? decidedBy)));
        if (pulls.Contains(PullOutcome.Forgotten))
        {
            Announce();
            await PersistAsync();
        }

        return pulls.Count(outcome => outcome == PullOutcome.Pulled);
    }

    public Task<bool> IsQuotingHaltedAsync() => Task.FromResult(desk.IsHalted);

    private void PullAgainWhileHalted(QuoteStreamView view)
    {
        if (desk.Halt is { } halt && view.Status == StreamingStatus)
        {
            _ = PullOrForgetAsync(view.RequestId, halt.DecidedBy);
        }
    }

    private enum PullOutcome
    {
        Pulled,
        Forgotten,
        Failed,
    }

    private async Task<PullOutcome> PullOrForgetAsync(Guid requestId, string decidedBy)
    {
        try
        {
            await GrainFactory.GetGrain<IQuoteStreamGrain>(requestId).PullAsync(decidedBy);
            return PullOutcome.Pulled;
        }
        catch (QuoteStreamUnavailableException)
        {
            views.Remove(requestId);
            LogFollowedRequestMissing(requestId);
            return PullOutcome.Forgotten;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogPullFailed(exception, requestId);
            return PullOutcome.Failed;
        }
    }

    public async Task ResumeQuotingAsync(string decidedBy)
    {
        if (desk.ResumeQuoting())
        {
            LogResumed(decidedBy);
            await PersistAsync();
        }
    }

    public Task<DeskQuotingStatus> DescribeDeskAsync()
    {
        exposure.ForgetExpiredChains(timeProvider.GetUtcNow());
        var held = exposure.ByUnderlying().Select(underlying => new DeskUnderlyingExposure(underlying.UnderlyingSymbol, underlying.DollarDelta, underlying.VegaPerVolatilityPoint)).ToArray();
        var limits = options.Value.GreekLimits;
        return Task.FromResult(desk.Halt is { } halt
            ? new DeskQuotingStatus(true, halt.At, halt.DecidedBy, halt.Reason, held, exposure.NetVegaPerVolatilityPoint, limits.MaximumNetDollarDeltaPerUnderlying, limits.MaximumNetVegaPerVolatilityPoint)
            : new DeskQuotingStatus(false, null, null, null, held, exposure.NetVegaPerVolatilityPoint, limits.MaximumNetDollarDeltaPerUnderlying, limits.MaximumNetVegaPerVolatilityPoint));
    }

    public Task<AutoPricingRulesView> DescribeAutoPricingRulesAsync() =>
        Task.FromResult(record.State.AutoPricingRules is { } stored
            ? new AutoPricingRulesView([.. stored], false, record.State.AutoPricingRulesChangedBy, record.State.AutoPricingRulesChangedAt)
            : new AutoPricingRulesView([.. options.Value.EffectiveAutoPricingRules().Rules.Select(QuoteStreamMapping.ToLine)], true, null, null));

    public async Task<string?> SetAutoPricingRulesAsync(AutoPricingRuleLine[] rules, string decidedBy)
    {
        var entities = new AutoPricingRules([.. rules.Select(QuoteStreamMapping.ToEntity)]);
        if (!entities.IsValid)
        {
            return IQuoteBlotterGrain.InvalidAutoPricingRules;
        }

        record.State.AutoPricingRules = [.. entities.Rules.Select(QuoteStreamMapping.ToLine)];
        record.State.AutoPricingRulesChangedBy = decidedBy;
        record.State.AutoPricingRulesChangedAt = timeProvider.GetUtcNow();
        await PersistAsync();
        LogAutoPricingRulesChanged(decidedBy, entities.Rules.Count);
        return null;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "{DecidedBy} set {RuleCount} auto-pricing rules")]
    private partial void LogAutoPricingRulesChanged(string decidedBy, int ruleCount);

    public async Task<string?> ReserveExposureAsync(IReadOnlyList<DeskChainGreeks> trade)
    {
        var greeks = trade.Select(QuoteStreamMapping.ToEntity).ToArray();
        exposure.ForgetExpiredChains(timeProvider.GetUtcNow());
        if (exposure.RefusalOf(greeks, options.Value.GreekLimits) is { } refusal)
        {
            LogExposureRefused(refusal.ToString());
            return refusal.ToString();
        }

        exposure.Book(greeks);
        await PersistAsync();
        return null;
    }

    public async Task ReleaseExposureAsync(IReadOnlyList<DeskChainGreeks> trade)
    {
        exposure.Release(trade.Select(QuoteStreamMapping.ToEntity).ToArray());
        await PersistAsync();
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "A trade was refused: it would take the desk {Refusal}")]
    private partial void LogExposureRefused(string refusal);

    private static bool IsOpen(QuoteStreamView view) => view.Status is StreamingStatus or PulledStatus;

    [LoggerMessage(Level = LogLevel.Warning, Message = "Request {RequestId} was still shown open after its expiry; refreshed from the request: {Status}")]
    private partial void LogOverdueRequestRefreshed(Guid requestId, string status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Quoting halted by {DecidedBy}: {Reason}")]
    private partial void LogHalted(string decidedBy, string reason);

    [LoggerMessage(Level = LogLevel.Information, Message = "Quoting resumed by {DecidedBy}")]
    private partial void LogResumed(string decidedBy);

    private bool ForgetSettledStreamsBefore(DateTimeOffset threshold)
    {
        var forgotten = false;
        foreach (var (requestId, entry) in views.ToArray())
        {
            if (entry.View.Status is not (StreamingStatus or PulledStatus) && entry.RecordedAt < threshold)
            {
                views.Remove(requestId);
                forgotten = true;
            }
        }

        return forgotten;
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "Request {RequestId} could not be pulled while the desk is halted; it is pulled again when it reports itself streaming")]
    private partial void LogPullFailed(Exception exception, Guid requestId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Followed request {RequestId} could not be read back")]
    private partial void LogFollowedRequestMissing(Guid requestId);

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
}
