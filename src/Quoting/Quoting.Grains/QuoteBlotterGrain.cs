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

    private static readonly TimeSpan TellingTimeout = TimeSpan.FromSeconds(5);
    private IGrainTimer? tellingTimer;
    private QuotingDesk desk = new();
    private LimitRaises limitRaises = new();
    private DeskRequests requests = null!;
    private DeskRisk risk = null!;
    private UnconfirmedTrades unconfirmedTrades = null!;
    private Task learningShocks = Task.CompletedTask;
    private TraderPresence presence = new(DateTimeOffset.MinValue);

    public override Task OnActivateAsync(CancellationToken cancellationToken)
    {
        desk = record.State.ToDesk();
        limitRaises = new LimitRaises((record.State.LimitRaises ?? []).Select(LimitRaiseMapping.ToEntity));
        requests = new DeskRequests(record.State.FollowedRequests, desk, GrainFactory, PersistAsync, timeProvider, logger);
        risk = new DeskRisk(record.State.HeldGreeks, record.State.ToHedgeLedger(timeProvider.GetUtcNow()), expirySchedule.ExpiresAt, timeProvider);
        unconfirmedTrades = new UnconfirmedTrades(GrainFactory, ReleaseExposureAsync, logger);
        var overdueCheck = options.Value.OverdueRequestCheckInterval;
        if (requests.AwaitsReload)
        {
            this.RegisterGrainTimer(_ => requests.ReloadAsync(), TimeSpan.Zero, overdueCheck);
        }

        this.RegisterGrainTimer(_ => requests.RefreshOverdueAsync(options.Value.OverdueRequestGrace), overdueCheck, overdueCheck);
        this.RegisterGrainTimer(_ => unconfirmedTrades.StartSettling(), overdueCheck, overdueCheck);
        this.RegisterGrainTimer(StartLearningShocksOfTheDeskAsync, options.Value.StressMeasureInterval, options.Value.StressMeasureInterval);
        this.RegisterGrainTimer(_ => requests.PullWhatStillStreamsWhileHaltedAsync(), new GrainTimerCreationOptions(options.Value.HaltedPullRetry, options.Value.HaltedPullRetry) { Interleave = true });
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

    public Task RecordAsync(QuoteStreamView view) => requests.RecordAsync(view, SettledStreamRetention);

    private async Task PersistAsync()
    {
        record.State.FollowedRequests = [.. requests.RequestIds];
        record.State.HaltedAt = desk.Halt?.At;
        record.State.HaltedBy = desk.Halt?.DecidedBy;
        record.State.HaltReason = desk.Halt?.Reason;
        record.State.LiftedHalts = [.. desk.LiftedHalts.Select(lifted => new DeskLiftedHalt(lifted.Halt.At, lifted.Halt.DecidedBy, lifted.Halt.Reason, lifted.LiftedAt, lifted.LiftedBy))];
        record.State.LimitRaises = [.. limitRaises.OpenAt(timeProvider.GetUtcNow()).Select(LimitRaiseMapping.ToContract)];
        record.State.HeldGreeks = [.. risk.HeldChains()];
        record.State.HedgeFlows = [.. risk.ListHedgeFlows().Select(QuoteStreamMapping.ToContract)];
        record.State.HedgeFlowsCompleteSince = risk.HedgeFlowsCompleteSince;
        await record.WriteStateAsync();
    }

    public IAsyncEnumerable<IReadOnlyList<QuoteStreamView>> WatchAsync(CancellationToken cancellationToken) => requests.WatchAsync(cancellationToken);

    public IAsyncEnumerable<BlotterChanges> WatchChangesAsync(CancellationToken cancellationToken) => requests.WatchChangesAsync(cancellationToken);

    public Task<string?> AdmitAsync(string clientId, decimal quantity)
    {
        return Task.FromResult(options.Value.RiskLimits.RefusalOfRequest(quantity, requests.OpenStreamsOf(clientId), desk.IsHalted)?.ToString());
    }

    public async Task<int> HaltQuotingAsync(string reason, string decidedBy)
    {
        if (desk.HaltQuoting(timeProvider.GetUtcNow(), decidedBy, reason))
        {
            LogHalted(decidedBy, reason);
            await PersistAndTellAsync(UntoldDeskDecision.OfHalt(desk.Halt!.At, decidedBy, desk.Halt.Reason));
        }

        requests.FollowDeskHalt();

        return await requests.PullAllAsync(desk.Halt?.DecidedBy ?? decidedBy, options.Value.HaltAnswerDelay);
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

    public async Task ResumeQuotingAsync(string decidedBy)
    {
        if (desk.ResumeQuoting(timeProvider.GetUtcNow(), decidedBy))
        {
            LogResumed(decidedBy);
            await PersistAndTellAsync(UntoldDeskDecision.OfResumption(desk.LiftedHalts[0].LiftedAt, decidedBy, desk.LiftedHalts[0].Halt.Reason));
        }

        requests.FollowDeskHalt();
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
        risk.ForgetExpiredChains();
        var held = risk.ExposureByUnderlying();
        var raisedLimits = CurrentLimits();
        var limits = raisedLimits.Greeks;
        var watch = options.Value.AbsenceWatch;
        var absenceHaltAt = watch.Warns(presence.LastPresence, timeProvider.GetUtcNow()) ? watch.HaltAt(presence.LastPresence) : null;
        var status = desk.Halt is { } halt
            ? new DeskQuotingStatus(true, halt.At, halt.DecidedBy, halt.Reason, held, risk.NetVegaPerVolatilityPoint, limits.MaximumNetDollarDeltaPerUnderlying, limits.MaximumNetVegaPerVolatilityPoint, null, record.State.Hedges)
            : new DeskQuotingStatus(false, null, null, null, held, risk.NetVegaPerVolatilityPoint, limits.MaximumNetDollarDeltaPerUnderlying, limits.MaximumNetVegaPerVolatilityPoint, absenceHaltAt, record.State.Hedges);
        return Task.FromResult(status with
        {
            WorstStressLoss = risk.WorstStressLoss,
            AwaitedHedges = [.. (record.State.AwaitedHedges ?? []).Select(hedge => new AwaitedHedgeLine(hedge.HedgeId, hedge.UnderlyingSymbol, hedge.Side, hedge.Units))],
            MaximumStressLoss = raisedLimits.Stress.MaximumLoss,
            LargestExpiryVega = risk.ExpiryWithTheMostVega(),
            MaximumNetVegaPerExpiry = limits.MaximumNetVegaPerExpiry,
            LargestNearExpiryLoss = risk.LargestNearExpiryLoss(options.Value.NearExpiryWatch),
            NearExpiryLossToWarnAt = options.Value.NearExpiryLossToWarnAt,
            LiftedHalts = record.State.LiftedHalts,
            PresentTraders = [.. presence.PresentAt(timeProvider.GetUtcNow())],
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
        risk.Book(hedge, fill.Fees);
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
        risk.ForgetExpiredChains();
        if (risk.RefusalOf(trade, CurrentLimits()) is { } refusal)
        {
            LogExposureRefused(refusal.ToString());
            return refusal.ToString();
        }

        risk.Book(trade);
        await PersistAsync();
        return null;
    }

    public async Task ReleaseExposureAsync(IReadOnlyList<DeskChainGreeks> trade)
    {
        risk.Release(trade);
        await PersistAsync();
    }

    public Task KeepExposureOfUnconfirmedTradeAsync(Guid requestId, IReadOnlyList<DeskChainGreeks> trade) =>
        unconfirmedTrades.KeepReservedAsync(requestId, trade);

    public Task<decimal> AcceptableExposureShareAsync(IReadOnlyList<DeskChainGreeks> trade)
    {
        risk.ForgetExpiredChains();
        return Task.FromResult(risk.AcceptableShareOf(trade, CurrentLimits()));
    }

    public Task<RiskAfterTrade> DescribeRiskAfterAsync(string underlyingSymbol, IReadOnlyList<DeskChainGreeks> trade)
    {
        risk.ForgetExpiredChains();
        var (before, after) = risk.MeasuredWith(trade, underlyingSymbol);
        return Task.FromResult(new RiskAfterTrade(
            QuoteStreamMapping.ToContract(before),
            QuoteStreamMapping.ToContract(after),
            after.IsEstimated,
            risk.RefusalOf(trade, CurrentLimits())?.ToString()));
    }

    public Task<IReadOnlyList<DeskChainGreeks>> DescribeHoldingsAsync()
    {
        risk.ForgetExpiredChains();
        return Task.FromResult<IReadOnlyList<DeskChainGreeks>>([.. risk.HeldChains()]);
    }

    public async Task<HedgeResultLine[]?> DescribeHedgeResultAsync(DateTimeOffset since) =>
        risk.UnderlyingsHedgedSince(since) is { } underlyings
            ? await Task.WhenAll([.. underlyings.Select(underlyingSymbol => HedgeResultOfAsync(underlyingSymbol, since))])
            : null;

    private async Task<HedgeResultLine> HedgeResultOfAsync(string underlyingSymbol, DateTimeOffset since)
    {
        var spots = await GrainFactory.GetGrain<IUnderlyingGrain>(underlyingSymbol).DescribeSpotHistoryAsync();
        return risk.HedgeResultOf(underlyingSymbol, since, spots);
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
        risk.ForgetExpiredChains();
        try
        {
            if (risk.HeldChains().Any())
            {
                var measured = await GrainFactory.GetGrain<IDeskStressGrain>(IDeskStressGrain.Desk).MeasureAsync();
                risk.LearnShocks(measured.Shocks ?? []);
            }

            risk.ForgetShocksOfWhatIsNoLongerHeld();
        }
        catch (Exception exception)
        {
            LogStressNotMeasured(exception);
        }
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The stress of the desk could not be measured; its worst loss is read from the last measure")]
    private partial void LogStressNotMeasured(Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "A trade was refused: it would take the desk {Refusal}")]
    private partial void LogExposureRefused(string refusal);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Quoting halted by {DecidedBy}: {Reason}")]
    private partial void LogHalted(string decidedBy, string reason);

    [LoggerMessage(Level = LogLevel.Information, Message = "Quoting resumed by {DecidedBy}")]
    private partial void LogResumed(string decidedBy);
}
