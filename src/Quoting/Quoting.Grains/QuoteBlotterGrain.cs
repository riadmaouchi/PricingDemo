using System.Runtime.CompilerServices;
using Messaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Orleans.Concurrency;
using Pricing.Contracts;
using Quoting.Contracts;
using Quoting.Entities;
using Quoting.UseCases;
using RequestHistory.Contracts;

namespace Quoting.Grains;

[Reentrant]
public sealed partial class QuoteBlotterGrain(
    [PersistentState("desk", QuotingStorage.Name)] IPersistentState<QuotingDeskRecord> record,
    [FromKeyedServices(MarketClock.Key)] TimeProvider timeProvider,
    IOptions<QuotingGrainOptions> options,
    IHedgeVenue hedgeVenue,
    IOptionExpirySchedule expirySchedule,
    IMessagePublisher publisher,
    ILogger<QuoteBlotterGrain> logger) : Grain, IQuoteBlotterGrain
{
    public static readonly TimeSpan SettledStreamRetention = TimeSpan.FromMinutes(5);

    public const int KeptHedgeOrders = 50;

    public const int KeptParentOrders = 200;

    private readonly FollowedRequests followed = new();
    private readonly HashSet<Guid> requestsToReload = [];
    private readonly HashSet<Guid> requestsBeingPulled = [];
    private static readonly TimeSpan TellingTimeout = TimeSpan.FromSeconds(5);
    private IGrainTimer? tellingTimer;
    private QuotingDesk desk = new();
    private LimitRaises limitRaises = new();
    private DeskExposure exposure = new();
    private DeskBook book = new(expirySchedule.ExpiresAt);
    private HedgeLedger hedgeLedger = new(DateTimeOffset.MinValue, []);
    private readonly UnitShocks shocks = new();
    private Task learningShocks = Task.CompletedTask;
    private long sequence;
    private TaskCompletionSource changed = NewSignal();
    private TraderPresence presence = new(DateTimeOffset.MinValue);

    public override Task OnActivateAsync(CancellationToken cancellationToken)
    {
        desk = record.State.ToDesk();
        limitRaises = new LimitRaises((record.State.LimitRaises ?? []).Select(LimitRaiseMapping.ToEntity));
        followed.FollowDeskHalt(desk.IsHalted);
        exposure = new DeskExposure(record.State.HeldGreeks.Select(QuoteStreamMapping.ToEntity), expirySchedule.ExpiresAt);
        book = new DeskBook(expirySchedule.ExpiresAt);
        BookHoldings(record.State.HeldGreeks);
        hedgeLedger = record.State.ToHedgeLedger(timeProvider.GetUtcNow());
        requestsToReload.UnionWith(record.State.FollowedRequests);
        var overdueCheck = options.Value.OverdueRequestCheckInterval;
        if (requestsToReload.Count > 0)
        {
            this.RegisterGrainTimer(ReloadFollowedRequestsAsync, TimeSpan.Zero, overdueCheck);
        }

        this.RegisterGrainTimer(RefreshOverdueRequestsAsync, overdueCheck, overdueCheck);
        this.RegisterGrainTimer(StartLearningShocksOfTheDeskAsync, options.Value.StressMeasureInterval, options.Value.StressMeasureInterval);
        this.RegisterGrainTimer(PullWhatStillStreamsWhileHaltedAsync, new GrainTimerCreationOptions(options.Value.HaltedPullRetry, options.Value.HaltedPullRetry) { Interleave = true });
        this.RegisterGrainTimer(SettleAwaitedHedgesAsync, options.Value.AwaitedHedgeRetry, options.Value.AwaitedHedgeRetry);
        TellTheDecisionLog();
        presence = new TraderPresence(timeProvider.GetUtcNow());
        if (options.Value.AbsenceWatch.IsOn)
        {
            var presenceCheck = options.Value.TraderPresenceCheckInterval;
            this.RegisterGrainTimer(HaltWhenNoTraderIsPresentAsync, presenceCheck, presenceCheck);
        }

        return Task.CompletedTask;
    }

    public async Task RecordAsync(QuoteStreamView view)
    {
        var isNew = followed.Record(view, timeProvider.GetUtcNow());
        PullAgainWhileHalted(view);
        var forgotten = followed.ForgetSettledBefore(timeProvider.GetUtcNow() - SettledStreamRetention);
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
                    var view = await GrainFactory.GetGrain<IQuoteStreamGrain>(requestId).DescribeAsync();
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

    private async Task RefreshOverdueRequestsAsync(CancellationToken cancellationToken)
    {
        var overdue = followed.OverdueAt(timeProvider.GetUtcNow(), options.Value.OverdueRequestGrace);
        foreach (var requestId in overdue)
        {
            try
            {
                var view = await GrainFactory.GetGrain<IQuoteStreamGrain>(requestId).DescribeAsync();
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
            await PersistAsync();
        }
    }

    private async Task PersistAsync()
    {
        record.State.FollowedRequests = [.. followed.RequestIds.Union(requestsToReload)];
        record.State.HaltedAt = desk.Halt?.At;
        record.State.HaltedBy = desk.Halt?.DecidedBy;
        record.State.HaltReason = desk.Halt?.Reason;
        record.State.LiftedHalts = [.. desk.LiftedHalts.Select(lifted => new DeskLiftedHalt(lifted.Halt.At, lifted.Halt.DecidedBy, lifted.Halt.Reason, lifted.LiftedAt, lifted.LiftedBy))];
        record.State.LimitRaises = [.. limitRaises.OpenAt(timeProvider.GetUtcNow()).Select(LimitRaiseMapping.ToContract)];
        record.State.HeldGreeks = [.. HeldChains()];
        record.State.HedgeFlows = [.. hedgeLedger.Flows.Select(QuoteStreamMapping.ToContract)];
        record.State.HedgeFlowsCompleteSince = hedgeLedger.CompleteSince;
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

    public Task<string?> AdmitAsync(string clientId, decimal quantity)
    {
        var now = timeProvider.GetUtcNow();
        var openStreamsOfTheClient = followed.OpenStreamsOf(clientId, now);
        return Task.FromResult(options.Value.RiskLimits.RefusalOfRequest(quantity, openStreamsOfTheClient, desk.IsHalted)?.ToString());
    }

    public async Task<int> HaltQuotingAsync(string reason, string decidedBy)
    {
        if (desk.HaltQuoting(timeProvider.GetUtcNow(), decidedBy, reason))
        {
            LogHalted(decidedBy, reason);
            await PersistAndTellAsync(UntoldDeskDecision.OfHalt(desk.Halt!.At, decidedBy, desk.Halt.Reason));
        }

        if (followed.FollowDeskHalt(desk.IsHalted))
        {
            Announce();
        }

        var pulls = followed.StreamingRequests().Select(requestId => PullOrForgetAsync(requestId, desk.Halt?.DecidedBy ?? decidedBy)).ToArray();
        var answered = ForgetMissingRequestsOnceAnsweredAsync(pulls);
        try
        {
            await answered.WaitAsync(options.Value.HaltAnswerDelay, timeProvider);
        }
        catch (TimeoutException) when (!answered.IsCompleted)
        {
            LogPullsUnanswered(pulls.Count(pull => !pull.IsCompleted));
        }

        return pulls.Count(pull => pull is { IsCompletedSuccessfully: true, Result: PullOutcome.Pulled });
    }

    private async Task ForgetMissingRequestsOnceAnsweredAsync(IReadOnlyCollection<Task<PullOutcome>> pulls)
    {
        var outcomes = await Task.WhenAll(pulls);
        if (outcomes.Contains(PullOutcome.Forgotten))
        {
            Announce();
            await PersistAsync();
        }
    }

    private async Task PullWhatStillStreamsWhileHaltedAsync(CancellationToken cancellationToken)
    {
        if (desk.Halt is { } halt)
        {
            var unanswered = followed.StreamingRequests().Except(requestsBeingPulled).ToArray();
            await ForgetMissingRequestsOnceAnsweredAsync([.. unanswered.Select(requestId => PullOrForgetAsync(requestId, halt.DecidedBy))]);
        }
    }

    private async Task PersistAndTellAsync(UntoldDeskDecision decision)
    {
        (record.State.UntoldDecisions ??= []).Add(decision);
        await PersistAsync();
        TellTheDecisionLog();
    }

    private void TellTheDecisionLog()
    {
        if (record.State.UntoldDecisions is { Count: > 0 })
        {
            tellingTimer ??= this.RegisterGrainTimer(TellUntoldDecisionsAsync, new GrainTimerCreationOptions(TimeSpan.Zero, options.Value.DecisionLogRetry) { KeepAlive = true });
        }
    }

    private async Task TellUntoldDecisionsAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (record.State.UntoldDecisions is [var untold, ..])
            {
                using var telling = new CancellationTokenSource(TellingTimeout, timeProvider);
                await publisher.PublishIdempotentlyAsync(DeskDecisionTopics.DecisionsTaken, IQuoteBlotterGrain.Desk, untold.DecisionId.ToString(), untold.ToDecision(), telling.Token);
                record.State.UntoldDecisions.Remove(untold);
                await PersistAsync();
            }

            tellingTimer?.Dispose();
            tellingTimer = null;
        }
        catch (Exception exception)
        {
            LogTellingDeferred(exception);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Decisions of the desk wait to be told to the decision log")]
    private partial void LogTellingDeferred(Exception exception);

    public Task<bool> IsQuotingHaltedAsync() => Task.FromResult(desk.IsHalted);

    public Task ReportPresenceAsync(string trader)
    {
        presence.Report(trader, timeProvider.GetUtcNow());
        return Task.CompletedTask;
    }

    private async Task HaltWhenNoTraderIsPresentAsync(CancellationToken cancellationToken)
    {
        if (desk.IsHalted || !options.Value.AbsenceWatch.IsDue(presence.LastPresence, timeProvider.GetUtcNow()))
        {
            return;
        }

        LogNoTraderPresent(presence.LastPresence);
        await HaltQuotingAsync(AbsenceWatch.HaltReason, AbsenceWatch.HaltedBy);
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "No trader reported presence since {LastPresence}; the desk halts")]
    private partial void LogNoTraderPresent(DateTimeOffset lastPresence);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The desk is halted; {Unanswered} requests have not answered their pull yet and are pulled again until they do")]
    private partial void LogPullsUnanswered(int unanswered);

    private void PullAgainWhileHalted(QuoteStreamView view)
    {
        if (desk.Halt is { } halt && view.Status == FollowedRequests.StreamingStatus)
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
        requestsBeingPulled.Add(requestId);
        try
        {
            await GrainFactory.GetGrain<IQuoteStreamGrain>(requestId).PullAsync(decidedBy);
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

    public async Task ResumeQuotingAsync(string decidedBy)
    {
        if (desk.ResumeQuoting(timeProvider.GetUtcNow(), decidedBy))
        {
            LogResumed(decidedBy);
            await PersistAndTellAsync(UntoldDeskDecision.OfResumption(desk.LiftedHalts[0].LiftedAt, decidedBy, desk.LiftedHalts[0].Halt.Reason));
        }

        if (followed.FollowDeskHalt(desk.IsHalted))
        {
            Announce();
        }
    }

    private DeskLimits CurrentLimits() => limitRaises.AppliedTo(options.Value.DeskLimits, timeProvider.GetUtcNow());

    public Task<string?> AskLimitRaiseAsync(string limit, decimal raisedTo, string reason, string traderId, string traderName) =>
        Enum.GetNames<DeskLimit>().Contains(limit, StringComparer.Ordinal)
            ? DecideOnRaiseAsync(
                now => limitRaises.Ask(Enum.Parse<DeskLimit>(limit), raisedTo, reason, new DeskTrader(traderId, traderName), options.Value.DeskLimits, now),
                (raise, _) => UntoldDeskDecision.OfRaiseAsked(raise))
            : Task.FromResult<string?>(IQuoteBlotterGrain.UnknownLimit);

    public Task<string?> ApproveLimitRaiseAsync(Guid raiseId, string traderId, string traderName) =>
        DecideOnRaiseAsync(
            now => limitRaises.Approve(raiseId, new DeskTrader(traderId, traderName), now),
            (raise, now) => UntoldDeskDecision.OfRaiseApproved(raise, now, traderName));

    public Task<string?> EndLimitRaiseAsync(Guid raiseId, string traderName) =>
        DecideOnRaiseAsync(
            now => limitRaises.End(raiseId, now),
            (raise, now) => UntoldDeskDecision.OfRaiseEnded(raise, now, traderName));

    private async Task<string?> DecideOnRaiseAsync(Func<DateTimeOffset, LimitRaiseOutcome> decide, Func<LimitRaise, DateTimeOffset, UntoldDeskDecision> decisionOf)
    {
        var now = timeProvider.GetUtcNow();
        var before = limitRaises.OpenAt(now);
        var (raise, refusal) = decide(now);
        if (raise is null)
        {
            return refusal?.ToString();
        }

        var decision = decisionOf(raise, now);
        try
        {
            await PersistAndTellAsync(decision);
        }
        catch
        {
            limitRaises = new LimitRaises(before);
            record.State.UntoldDecisions?.Remove(decision);
            throw;
        }

        LogLimitRaiseDecided(decision.DecidedBy, decision.Kind, decision.After);
        return null;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "{DecidedBy} decided on a raise of a desk limit, {Kind}: {After}")]
    private partial void LogLimitRaiseDecided(string decidedBy, string kind, string after);

    public Task<DeskQuotingStatus> DescribeDeskAsync()
    {
        exposure.ForgetExpiredChains(timeProvider.GetUtcNow());
        var held = exposure.ByUnderlying().Select(underlying => new DeskUnderlyingExposure(underlying.UnderlyingSymbol, underlying.DollarDelta, underlying.VegaPerVolatilityPoint)).ToArray();
        var raisedLimits = CurrentLimits();
        var limits = raisedLimits.Greeks;
        var watch = options.Value.AbsenceWatch;
        var absenceHaltAt = watch.Warns(presence.LastPresence, timeProvider.GetUtcNow()) ? watch.HaltAt(presence.LastPresence) : null;
        var worstLoss = StressLossLimit.WorstLossOf(ProfitAndLossUnderStress(HeldChains()));
        var nearExpiry = options.Value.NearExpiryWatch.LargestOf(HeldChains().Select(QuoteStreamMapping.ToStressedChain), shocks.ChangesOf, expirySchedule.ExpiresAt, timeProvider.GetUtcNow());
        var status = desk.Halt is { } halt
            ? new DeskQuotingStatus(true, halt.At, halt.DecidedBy, halt.Reason, held, exposure.NetVegaPerVolatilityPoint, limits.MaximumNetDollarDeltaPerUnderlying, limits.MaximumNetVegaPerVolatilityPoint, null, record.State.Hedges)
            : new DeskQuotingStatus(false, null, null, null, held, exposure.NetVegaPerVolatilityPoint, limits.MaximumNetDollarDeltaPerUnderlying, limits.MaximumNetVegaPerVolatilityPoint, absenceHaltAt, record.State.Hedges);
        return Task.FromResult(status with
        {
            WorstStressLoss = worstLoss,
            AwaitedHedges = [.. (record.State.AwaitedHedges ?? []).Select(hedge => new AwaitedHedgeLine(hedge.HedgeId, hedge.UnderlyingSymbol, hedge.Side, hedge.Units))],
            MaximumStressLoss = raisedLimits.Stress.MaximumLoss,
            LargestExpiryVega = exposure.ExpiryWithTheMostVega() is { } expiry ? new DeskExpiryVega(expiry.UnderlyingSymbol, expiry.ExpiryDate, expiry.VegaPerVolatilityPoint) : null,
            MaximumNetVegaPerExpiry = limits.MaximumNetVegaPerExpiry,
            LargestNearExpiryLoss = nearExpiry is null ? null : new DeskNearExpiryLoss(nearExpiry.UnderlyingSymbol, nearExpiry.ExpiryDate, nearExpiry.Loss),
            NearExpiryLossToWarnAt = options.Value.NearExpiryLossToWarnAt,
            LiftedHalts = record.State.LiftedHalts,
            LimitRaises = [.. limitRaises.OpenAt(timeProvider.GetUtcNow()).Select(LimitRaiseMapping.ToContract)],
        });
    }

    public async Task FollowHedgeOrderAsync(Guid orderId)
    {
        var orders = record.State.HedgeOrders ??= [];
        if (orders.Contains(orderId))
        {
            return;
        }

        orders.Insert(0, orderId);
        if (orders.Count > KeptHedgeOrders)
        {
            orders.RemoveRange(KeptHedgeOrders, orders.Count - KeptHedgeOrders);
        }

        await record.WriteStateAsync();
    }

    public async Task FollowParentOrderAsync(FollowedParentOrder order)
    {
        var orders = record.State.ParentOrders ??= [];
        if (orders.Exists(known => known.OrderId == order.OrderId))
        {
            return;
        }

        orders.Insert(0, order);
        if (orders.Count > KeptParentOrders)
        {
            orders.RemoveRange(KeptParentOrders, orders.Count - KeptParentOrders);
        }

        await record.WriteStateAsync();
    }

    public Task<IReadOnlyList<FollowedParentOrder>> DescribeParentOrdersAsync() =>
        Task.FromResult<IReadOnlyList<FollowedParentOrder>>([.. record.State.ParentOrders ?? []]);

    public Task<IReadOnlyList<Guid>> DescribeHedgeOrdersAsync() =>
        Task.FromResult<IReadOnlyList<Guid>>([.. record.State.HedgeOrders ?? []]);

    public Task<HedgeOutcome> HedgeAsync(string underlyingSymbol, string side, decimal units, string decidedBy) =>
        HedgeSliceAsync(Guid.CreateVersion7(), underlyingSymbol, side, units, decidedBy);

    public Task<HedgeOutcome> HedgeSliceAsync(Guid hedgeId, string underlyingSymbol, string side, decimal units, string decidedBy, decimal? limitPrice = null) =>
        BookHedgeAsync(hedgeId, underlyingSymbol, side, units, decidedBy, limitPrice, (underlying, hedgeSide) => hedgeVenue.ExecuteAsync(hedgeId, underlying, hedgeSide, units, limitPrice));

    public Task<HedgeOutcome> BookRestingFillAsync(Guid hedgeId, string underlyingSymbol, string side, decimal units, decimal price, string decidedBy, IReadOnlyList<HedgeVenueShare>? shares = null) =>
        BookHedgeAsync(hedgeId, underlyingSymbol, side, units, decidedBy, price, (_, _) => Task.FromResult(new HedgeExecution(RestingFillOf(units, price, shares))));

    private HedgeFill RestingFillOf(decimal units, decimal price, IReadOnlyList<HedgeVenueShare>? shares) =>
        shares is { Count: > 0 }
            ? new HedgeFill(units, price, string.Join(" + ", shares.Select(share => share.Venue)), timeProvider.GetUtcNow(), shares.Sum(share => share.Fees), [.. shares.Select(QuoteStreamMapping.ToShare)])
            : new HedgeFill(units, price, hedgeVenue.VenueName, timeProvider.GetUtcNow());

    private async Task<HedgeOutcome> BookHedgeAsync(
        Guid hedgeId,
        string underlyingSymbol,
        string side,
        decimal units,
        string decidedBy,
        decimal? limitPrice,
        Func<string, HedgeSide, Task<HedgeExecution>> executeOn)
    {
        if (!Enum.TryParse<HedgeSide>(side, ignoreCase: false, out var hedgeSide) || !Enum.IsDefined(hedgeSide))
        {
            throw new ArgumentException($"Side {side} is neither Buy nor Sell.", nameof(side));
        }

        if (AlreadyExecuted(hedgeId) is { } executed)
        {
            return new HedgeOutcome(true, null, executed);
        }

        if (DeskHedge.RefusalOf(units) is not null || string.IsNullOrWhiteSpace(underlyingSymbol))
        {
            return new HedgeOutcome(false, nameof(HedgeRefusal.NothingToHedge), null);
        }

        var underlying = underlyingSymbol.Trim().ToUpperInvariant();
        var execution = await executeOn(underlying, hedgeSide);
        if (AlreadyExecuted(hedgeId) is { } executedMeanwhile)
        {
            return new HedgeOutcome(true, null, executedMeanwhile);
        }

        if (execution.IsAwaited)
        {
            await AwaitAsync(new AwaitedHedge(hedgeId, underlying, side, units, decidedBy, limitPrice));
            return new HedgeOutcome(false, nameof(HedgeRefusal.AwaitingVenue), null);
        }

        var wasAwaited = record.State.AwaitedHedges?.RemoveAll(awaited => awaited.HedgeId == hedgeId) > 0;
        if (execution.Fill is not { } fill)
        {
            if (wasAwaited)
            {
                await PersistAsync();
            }

            hedgeVenue.ForgetAsync(hedgeId).Ignore();
            return new HedgeOutcome(false, nameof(HedgeRefusal.NoVenuePrice), null);
        }

        var hedge = new DeskHedge(hedgeId, underlying, hedgeSide, fill.Units, fill.Price, fill.Venue, fill.ExecutedAt, decidedBy);
        exposure.Book([hedge.Greeks]);
        book.Book(hedge.UnderlyingSymbol, DeskHedge.HeldWithoutExpiry, hedge.Holdings.Units);
        hedgeLedger.Record(underlying, hedge.Holdings.Units.Sum(held => held.Units), hedge.DollarDelta, fill.Fees, timeProvider.GetUtcNow());
        var line = new DeskHedgeLine(hedge.HedgeId, hedge.UnderlyingSymbol, hedge.Side.ToString(), hedge.Units, hedge.Price, hedge.Venue, hedge.ExecutedAt, hedge.DecidedBy, fill.Fees, fill.Shares?.Select(QuoteStreamMapping.ToLine).ToArray(), fill.Routing);
        record.State.Hedges = [line, .. (record.State.Hedges ?? []).Take(DeskHedge.KeptHedges - 1)];
        await PersistAsync();
        hedgeVenue.ForgetAsync(hedgeId).Ignore();
        LogHedged(underlying, hedge.Side.ToString(), hedge.Units, fill.Price, fill.Venue, line.Fees, decidedBy);
        return new HedgeOutcome(true, null, line);
    }

    private async Task AwaitAsync(AwaitedHedge hedge)
    {
        var awaited = record.State.AwaitedHedges ??= [];
        if (awaited.Exists(known => known.HedgeId == hedge.HedgeId))
        {
            return;
        }

        awaited.Add(hedge);
        await PersistAsync();
    }

    private async Task SettleAwaitedHedgesAsync(CancellationToken cancellationToken)
    {
        foreach (var awaited in (record.State.AwaitedHedges ?? []).ToArray())
        {
            await HedgeSliceAsync(awaited.HedgeId, awaited.UnderlyingSymbol, awaited.Side, awaited.Units, awaited.DecidedBy, awaited.LimitPrice);
        }
    }

    private DeskHedgeLine? AlreadyExecuted(Guid hedgeId) => record.State.Hedges?.Find(line => line.HedgeId == hedgeId);

    [LoggerMessage(Level = LogLevel.Information, Message = "Desk hedge on {Underlying}: {Side} {Units} at {Price} on {Venue} for {Fees} of fees, decided by {DecidedBy}")]
    private partial void LogHedged(string underlying, string side, decimal units, decimal price, string venue, decimal fees, string decidedBy);

    public Task<AutoPricingRulesView> DescribeAutoPricingRulesAsync()
    {
        ClientTierLine[] tiers = [.. (record.State.ClientTiers ?? []).OrderBy(entry => entry.Key, StringComparer.Ordinal).Select(entry => new ClientTierLine(entry.Key, entry.Value))];
        return Task.FromResult(record.State.AutoPricingRules is { } stored
            ? new AutoPricingRulesView([.. stored], false, record.State.AutoPricingRulesChangedBy, record.State.AutoPricingRulesChangedAt, tiers)
            : new AutoPricingRulesView([.. options.Value.EffectiveAutoPricingRules().Rules.Select(QuoteStreamMapping.ToLine)], true, null, null, tiers));
    }

    public async Task<string?> SetClientTierAsync(string clientId, string? tier, string decidedBy)
    {
        var current = new ClientTiers(record.State.ClientTiers ?? new Dictionary<string, string>());
        var normalized = string.IsNullOrWhiteSpace(tier) ? null : tier.Trim();
        var tiersAfter = current.With(clientId, normalized);
        if (string.IsNullOrWhiteSpace(clientId) || !ClientTiers.IsTierName(normalized) || !tiersAfter.IsValid)
        {
            return IQuoteBlotterGrain.InvalidClientTier;
        }

        record.State.ClientTiers = new Dictionary<string, string>(tiersAfter.TierByClient);
        await PersistAsync();
        LogClientTierChanged(decidedBy, clientId, normalized ?? "none");
        return null;
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "{DecidedBy} placed client {ClientId} in tier {Tier}")]
    private partial void LogClientTierChanged(string decidedBy, string clientId, string tier);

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
        LearnShocksOf(trade);
        var limits = CurrentLimits();
        var refused = exposure.RefusalOf(greeks, limits.Greeks)
            ?? limits.Stress.RefusalOf(ProfitAndLossUnderStress(HeldChains()), ProfitAndLossUnderStress(trade));
        if (refused is { } refusal)
        {
            LogExposureRefused(refusal.ToString());
            return refusal.ToString();
        }

        exposure.Book(greeks);
        BookHoldings(trade);
        RecordUnderlyingTraded(trade, 1);
        await PersistAsync();
        return null;
    }

    public Task<IReadOnlyList<DeskChainGreeks>> DescribeHoldingsAsync()
    {
        exposure.ForgetExpiredChains(timeProvider.GetUtcNow());
        book.ForgetExpiredChains(timeProvider.GetUtcNow());
        return Task.FromResult<IReadOnlyList<DeskChainGreeks>>([.. HeldChains()]);
    }

    private void RecordUnderlyingTraded(IEnumerable<DeskChainGreeks> trade, int sign)
    {
        foreach (var chain in trade.Where(chain => chain.ExpiryDate == DeskHedge.HeldWithoutExpiry))
        {
            hedgeLedger.Record(chain.UnderlyingSymbol, sign * (chain.HeldUnits ?? []).Sum(unit => unit.Units), sign * chain.DollarDelta, 0m, timeProvider.GetUtcNow());
        }
    }

    public async Task<HedgeResultLine[]?> DescribeHedgeResultAsync(DateTimeOffset since)
    {
        if (!hedgeLedger.Covers(since))
        {
            return null;
        }

        var held = book.OpenChains.Where(chain => chain.ExpiryDate == DeskHedge.HeldWithoutExpiry).Select(chain => chain.UnderlyingSymbol);
        return await Task.WhenAll(held.Union(hedgeLedger.UnderlyingsTradedSince(since)).Order(StringComparer.Ordinal).ToArray().Select(underlyingSymbol => HedgeResultOfAsync(underlyingSymbol, since)));
    }

    private async Task<HedgeResultLine> HedgeResultOfAsync(string underlyingSymbol, DateTimeOffset since)
    {
        var spots = await GrainFactory.GetGrain<IUnderlyingGrain>(underlyingSymbol).DescribeSpotHistoryAsync();
        if (book.UnitsHeldOn(underlyingSymbol, DeskHedge.HeldWithoutExpiry) is not { } unitsHeld)
        {
            return new HedgeResultLine(underlyingSymbol, null);
        }

        var movement = hedgeLedger.MovementSince(since, underlyingSymbol, unitsHeld.Sum(held => held.Units));
        var start = spots.SampledAt.AsSpan().IndexOf(HedgeLedger.QuarterOf(since));
        return new HedgeResultLine(underlyingSymbol, movement.ResultAt(start < 0 ? null : PriceOf(spots.Prices[start]), PriceOf(spots.Spot)));
    }

    private static decimal? PriceOf(double? spot) => spot is { } price ? decimal.Round((decimal)price, 8) : null;

    private IEnumerable<DeskChainGreeks> HeldChains()
    {
        var greeks = exposure.HeldChains().ToDictionary(chain => (chain.UnderlyingSymbol, chain.ExpiryDate));
        return greeks.Keys.Union(book.OpenChains).Select(chain => QuoteStreamMapping.ToContract(
            greeks.GetValueOrDefault(chain) ?? new ChainGreeks(chain.UnderlyingSymbol, chain.ExpiryDate, 0m, 0m),
            book.UnitsHeldOn(chain.UnderlyingSymbol, chain.ExpiryDate)));
    }

    private void BookHoldings(IEnumerable<DeskChainGreeks> chains)
    {
        foreach (var chain in chains)
        {
            book.Book(chain.UnderlyingSymbol, chain.ExpiryDate, QuoteStreamMapping.ToHeldUnits(chain));
        }
    }

    public Task<decimal> AcceptableExposureShareAsync(IReadOnlyList<DeskChainGreeks> trade)
    {
        exposure.ForgetExpiredChains(timeProvider.GetUtcNow());
        LearnShocksOf(trade);
        var limits = CurrentLimits();
        return Task.FromResult(Math.Min(
            exposure.AcceptableShareOf([.. trade.Select(QuoteStreamMapping.ToEntity)], limits.Greeks),
            limits.Stress.AcceptableShareOf(ProfitAndLossUnderStress(HeldChains()), ProfitAndLossUnderStress(trade))));
    }

    private IReadOnlyList<decimal> ProfitAndLossUnderStress(IEnumerable<DeskChainGreeks> chains) =>
        DeskStress.Of(StressGrid.Default, [.. chains.Select(QuoteStreamMapping.ToStressedChain)], shocks.ChangesOf).DeskProfitAndLoss;

    private void LearnShocksOf(IEnumerable<DeskChainGreeks> trade)
    {
        foreach (var chain in trade)
        {
            foreach (var unit in chain.HeldUnits ?? [])
            {
                if (unit.ChangesAfterEachMove is { } changes)
                {
                    shocks.Learn(chain.UnderlyingSymbol, unit.InstrumentId, changes);
                }
            }
        }
    }

    private Task StartLearningShocksOfTheDeskAsync(CancellationToken cancellationToken)
    {
        if (learningShocks.IsCompleted)
        {
            learningShocks = LearnShocksOfTheDeskAsync();
        }

        return Task.CompletedTask;
    }

    private async Task LearnShocksOfTheDeskAsync()
    {
        exposure.ForgetExpiredChains(timeProvider.GetUtcNow());
        book.ForgetExpiredChains(timeProvider.GetUtcNow());
        try
        {
            if (HeldChains().Any())
            {
                var measured = await GrainFactory.GetGrain<IDeskStressGrain>(IDeskStressGrain.Desk).MeasureAsync();
                foreach (var shock in measured.Shocks ?? [])
                {
                    shocks.Learn(shock.UnderlyingSymbol, shock.InstrumentId, shock.ChangesAfterEachMove);
                }
            }

            shocks.KeepOnly(HeldChains().SelectMany(chain => (chain.HeldUnits ?? []).Select(unit => (chain.UnderlyingSymbol, unit.InstrumentId))));
        }
        catch (Exception exception)
        {
            LogStressNotMeasured(exception);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The stress of the desk could not be measured; its worst loss is read from the last measure")]
    private partial void LogStressNotMeasured(Exception exception);

    public async Task ReleaseExposureAsync(IReadOnlyList<DeskChainGreeks> trade)
    {
        exposure.Release(trade.Select(QuoteStreamMapping.ToEntity).ToArray());
        foreach (var chain in trade)
        {
            book.Release(chain.UnderlyingSymbol, chain.ExpiryDate, QuoteStreamMapping.ToHeldUnits(chain));
        }

        RecordUnderlyingTraded(trade, -1);
        await PersistAsync();
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "A trade was refused: it would take the desk {Refusal}")]
    private partial void LogExposureRefused(string refusal);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Request {RequestId} was still shown open after its expiry; refreshed from the request: {Status}")]
    private partial void LogOverdueRequestRefreshed(Guid requestId, string status);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Quoting halted by {DecidedBy}: {Reason}")]
    private partial void LogHalted(string decidedBy, string reason);

    [LoggerMessage(Level = LogLevel.Information, Message = "Quoting resumed by {DecidedBy}")]
    private partial void LogResumed(string decidedBy);

    [LoggerMessage(Level = LogLevel.Error, Message = "Request {RequestId} could not be pulled while the desk is halted; it is pulled again when it reports itself streaming")]
    private partial void LogPullFailed(Exception exception, Guid requestId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Followed request {RequestId} could not be read back")]
    private partial void LogFollowedRequestMissing(Guid requestId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Followed request {RequestId} could not be read again; the desk keeps it and reads it later")]
    private partial void LogFollowedRequestUnread(Exception exception, Guid requestId);

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
}
