using System.Diagnostics;
using System.Runtime.CompilerServices;
using Messaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Orleans.Concurrency;
using Orleans.Journaling;
using Pricing.Contracts;
using Quoting.Contracts;
using Quoting.Entities;
using Quoting.UseCases;

namespace Quoting.Grains;

[Reentrant]
public sealed partial class QuoteStreamGrain(
    [FromKeyedServices(QuoteStreamJournal.Request)] IDurableValue<QuoteStreamSnapshot?> journaledRequest,
    [FromKeyedServices(QuoteStreamJournal.Decisions)] IDurableList<StreamDecision> journaledDecisions,
    [FromKeyedServices(QuoteStreamJournal.UnpublishedLegs)] IDurableValue<Guid[]?> journaledUnpublishedLegs,
    [FromKeyedServices(QuoteStreamJournal.SettledAt)] IDurableValue<DateTimeOffset?> journaledSettledAt,
    [FromKeyedServices(QuoteStreamJournal.HistoryArchived)] IDurableValue<bool> journaledHistoryArchived,
    [FromKeyedServices(QuoteStreamJournal.MarkOuts)] IDurableList<MarkOutPoint> journaledMarkOuts,
    IQuoteRequestJournalRetention journalRetention,
    IOptions<QuotingGrainOptions> options,
    IMessagePublisher publisher,
    IEconomicEventSchedule economicEvents,
    IContractMultipliers contractMultipliers,
    QuotingMetrics metrics,
    [FromKeyedServices(MarketClock.Key)] TimeProvider timeProvider,
    ILogger<QuoteStreamGrain> logger) : DurableGrain, IQuoteStreamGrain, IRemindable, IDisposable
{
    public const string UnpublishedLegsReminder = "unpublished-trade-legs";

    public const string AutoPricingRulesAuthor = "auto-pricing rules";
    private static readonly TimeSpan FeedRetryDelay = TimeSpan.FromSeconds(1);
    private const string DeskHalted = "DeskHalted";

    private QuoteStream? stream;
    private Dictionary<Guid, OptionPricingInputs> legInputs = [];
    private QuoteStreamView? latestView;
    private QuoteStreamStatus? shownStatus;
    private long viewSequence;
    private long recordedViewSequence;
    private Task blotterRecording = Task.CompletedTask;
    private TaskCompletionSource viewChanged = NewSignal();
    private Trade? unpublishedTrade;
    private Trade? journaledTrade;
    private Queue<LegFill> unpublishedFills = new();
    private Task? tradePublication;
    private bool journalBehind;

    public const string TradeNotRecorded = "TradeNotRecorded";
    private ActivityContext? tradeTraceContext;
    private CancellationTokenSource? pricingFeed;
    private DateTimeOffset? settledAt;
    private bool historyArchived;
    private (int Decisions, QuoteStreamStatus Status, long Version, int Unpublished, bool Settled, bool Archived, int MarkOuts)? persistedShape;
    private readonly List<MarkOutPoint> markOuts = [];
    private static readonly TimeSpan MarkOutReadTimeout = TimeSpan.FromSeconds(2);

    public async Task<QuoteStreamView> OpenAsync(StreamRequest request)
    {
        if (stream is not null)
        {
            return latestView!;
        }

        if (request.Quantity <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(request), request.Quantity, "A stream is requested for a positive quantity.");
        }

        if (await GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk).AdmitAsync(request.ClientId, request.Quantity * Math.Max(1, request.Legs?.Sum(leg => leg.Ratio) ?? 1)) is { } refusal)
        {
            throw new QuoteRequestRefusedException(refusal);
        }

        var settings = options.Value;
        stream = new QuoteStream(this.GetPrimaryKey(), request.ClientId, request.ToQuotedStrategy(), request.Quantity, timeProvider.GetUtcNow(), settings.StreamLifetime, settings.QuoteValidity, settings.MarketDataTolerance, request.HedgesDelta)
        {
            ClientName = string.IsNullOrWhiteSpace(request.ClientName) ? null : request.ClientName,
            ContractMultiplier = contractMultipliers.Of(request.UnderlyingSymbol),
        };
        var rulesOfTheDesk = await GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk).DescribeAutoPricingRulesAsync();
        autoPricingRules = QuoteStreamMapping.ToEntity(rulesOfTheDesk);
        clientTier = rulesOfTheDesk.TierOf(request.ClientId);
        if (autoPricingRules.PricingFor(stream.Option.UnderlyingSymbol, stream.Quantity, clientTier: clientTier, isAroundAnEvent: IsAroundAnEvent()) is var ruled && ruled != AutomaticPricing.Default)
        {
            stream.AdjustAutomaticPricing(ruled, timeProvider.GetUtcNow(), AutoPricingRulesAuthor);
        }

        StartQuoting();
        LogOpened(stream.RequestId, stream.ClientId, stream.Option.UnderlyingSymbol, stream.Quantity);
        await NotifyAsync();
        return latestView!;
    }

    public override async Task OnActivateAsync(CancellationToken cancellationToken)
    {
        if (journaledRequest.Value is not { } request)
        {
            return;
        }

        stream = QuoteStream.Restore(request with { Decisions = [.. journaledDecisions] }, options.Value.QuoteValidity, options.Value.MarketDataTolerance);
        stream.RecordRestoration(timeProvider.GetUtcNow());
        settledAt = journaledSettledAt.Value;
        historyArchived = journaledHistoryArchived.Value;
        markOuts.AddRange(journaledMarkOuts);
        var unpublished = (journaledUnpublishedLegs.Value ?? []).ToHashSet();
        unpublishedFills = new Queue<LegFill>(stream.LegFills.Where(fill => unpublished.Contains(fill.LegTradeId)));
        unpublishedTrade = unpublishedFills.Count > 0 ? stream.Trade : null;
        journaledTrade = stream.Trade;
        persistedShape = ShapeOf(stream);
        LogRestored(stream.RequestId, stream.Status.ToString(), unpublishedFills.Count);
        if (unpublishedTrade is not null)
        {
            await RemindUntilTheLegsArePublishedAsync();
        }
        if (stream.IsOpen || unpublishedTrade is not null || !historyArchived)
        {
            StartQuoting();
        }

        await NotifyAsync();
    }

    public async IAsyncEnumerable<QuoteStreamView> WatchAsync([EnumeratorCancellation] CancellationToken cancellationToken)
    {
        long delivered = 0;
        while (!cancellationToken.IsCancellationRequested)
        {
            var signal = viewChanged.Task;
            if (latestView is { } view && viewSequence > delivered)
            {
                delivered = viewSequence;
                yield return view;
                if (stream is { IsOpen: false })
                {
                    yield break;
                }

                continue;
            }

            if (stream is null)
            {
                throw new QuoteStreamUnavailableException($"No stream was requested under {this.GetPrimaryKey()}.");
            }

            await signal.WaitAsync(cancellationToken);
        }
    }

    public Task<QuoteStreamView> DescribeAsync()
    {
        OpenStream();
        return Task.FromResult(latestView!);
    }

    public Task<AcceptanceOutcome> AcceptAsync(long quoteVersion, string side, decimal? seenPrice) =>
        AcceptQuantityAsync(quoteVersion, side, seenPrice, null);

    public Task<AcceptanceOutcome> AcceptPartAsync(long quoteVersion, string side, decimal? seenPrice, decimal quantity) =>
        AcceptQuantityAsync(quoteVersion, side, seenPrice, quantity);

    private async Task<IReadOnlyDictionary<Guid, double[]>> ChangesPerUnitAsync(QuoteStream current, ClientSide side)
    {
        var changesPerUnit = new Dictionary<Guid, double[]>();
        foreach (var chain in current.DeskHoldingsOf(side, current.Quantity))
        {
            Guid[] optionIds = [.. chain.Units.Where(unit => !unit.IsTheUnderlying).Select(unit => unit.InstrumentId)];
            if (optionIds.Length == 0)
            {
                continue;
            }

            try
            {
                var values = await GrainFactory.GetGrain<IOptionChainGrain>(OptionChainGrainKey.For(chain.UnderlyingSymbol, chain.ExpiryDate))
                    .ValueUnderStressAsync(optionIds, QuoteStreamMapping.StressMoves)
                    .WaitAsync(options.Value.TradeStressTimeout, timeProvider, CancellationToken.None);
                foreach (var option in values)
                {
                    changesPerUnit[option.OptionId] = [.. option.ValuesAfterEachMove.Select(value => value - option.TheoreticalValue)];
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogTradeNotRevalued(exception, current.RequestId, chain.UnderlyingSymbol, chain.ExpiryDate);
            }
        }

        return changesPerUnit;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Request {RequestId}: the options on {Underlying} {Expiry} could not be revalued under stress; their loss is estimated from their greeks")]
    private partial void LogTradeNotRevalued(Exception exception, Guid requestId, string underlying, DateOnly expiry);

    private async Task<AcceptanceOutcome> AcceptQuantityAsync(long quoteVersion, string side, decimal? seenPrice, decimal? quantity)
    {
        var current = OpenStream();
        if (!QuoteStreamMapping.TryParseSide(side, out var clientSide))
        {
            throw new ArgumentException($"Side {side} is neither Buy nor Sell.", nameof(side));
        }

        if (!current.IsOpen)
        {
            return new AcceptanceOutcome(false, nameof(AcceptanceRejection.NotStreaming), null, null);
        }

        var traded = quantity ?? current.Quantity;
        if (!current.Offers(traded))
        {
            return new AcceptanceOutcome(false, nameof(AcceptanceRejection.QuantityNotOffered), null, null);
        }

        var blotter = GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk);
        var changesPerUnit = await ChangesPerUnitAsync(current, clientSide);
        var wholeRequest = QuoteStreamMapping.DeskTradeOf(current, clientSide, current.Quantity, changesPerUnit);
        if (current.CurrentQuote?.PriceFor(clientSide) is { } price && options.Value.RiskLimits.RefusalOfTrade(current.ExposureAt(price, traded)) is { } refusal)
        {
            var share = Math.Min(options.Value.RiskLimits.AcceptableShareOf(current.ExposureAt(price)), await blotter.AcceptableExposureShareAsync(wholeRequest));
            return new AcceptanceOutcome(false, refusal.ToString(), null, null, current.PartOf(share));
        }

        if (await blotter.IsQuotingHaltedAsync())
        {
            return new AcceptanceOutcome(false, DeskHalted, null, null);
        }

        var deskGreeks = QuoteStreamMapping.DeskTradeOf(current, clientSide, traded, changesPerUnit);
        if (await blotter.ReserveExposureAsync(deskGreeks) is { } exposureRefusal)
        {
            return new AcceptanceOutcome(false, exposureRefusal, null, null, current.PartOf(await blotter.AcceptableExposureShareAsync(wholeRequest)));
        }

        if (!await IsRemindedOfItsLegsAsync())
        {
            await blotter.ReleaseExposureAsync(deskGreeks);
            return new AcceptanceOutcome(false, TradeNotRecorded, null, null);
        }

        var acceptance = current.Accept(quoteVersion, clientSide, seenPrice, Guid.CreateVersion7(), timeProvider.GetUtcNow(), traded);
        if (acceptance.Trade is not { } trade)
        {
            await blotter.ReleaseExposureAsync(deskGreeks);
            await NotifyAsync();
            return new AcceptanceOutcome(false, acceptance.Rejection.ToString(), null, null);
        }

        unpublishedTrade = trade;
        unpublishedFills = new Queue<LegFill>(current.LegFills);
        tradeTraceContext = Activity.Current?.Context;
        try
        {
            await PersistIfChangedAsync();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            await blotter.ReleaseExposureAsync(deskGreeks);
            return new AcceptanceOutcome(false, TradeNotRecorded, null, null);
        }

        LogTraded(trade.RequestId, trade.Side.ToString(), trade.Quantity, trade.Price);
        _ = PublishTradeAsync();
        await ShowLatestViewAsync();
        _ = RecordOnTheBlotterWithoutWaitingAsync();
        return new AcceptanceOutcome(true, null, trade.TradeId, trade.Price);
    }

    public async Task CancelAsync()
    {
        OpenStream().Cancel(timeProvider.GetUtcNow());
        await NotifyAsync();
    }

    public async Task AdjustAutomaticPricingAsync(int halfSpreadInTicks, int skewInTicks, string decidedBy)
    {
        OpenStream().AdjustAutomaticPricing(new AutomaticPricing(halfSpreadInTicks, skewInTicks), timeProvider.GetUtcNow(), decidedBy);
        await NotifyAsync();
    }

    public async Task ShiftVolatilityAsync(double volatilityPoints, string decidedBy)
    {
        var shifted = OpenStream();
        if (Math.Abs(volatilityPoints) <= QuoteStream.MaximumVolatilityShift)
        {
            foreach (var chain in shifted.Strategy.Legs.GroupBy(leg => (leg.Option.UnderlyingSymbol, leg.Option.ExpiryDate)))
            {
                await AddExactShiftAsync(OptionChainGrainKey.For(chain.Key.UnderlyingSymbol, chain.Key.ExpiryDate), [.. chain.Select(leg => leg.Option.OptionId)], volatilityPoints);
            }
        }

        shifted.ShiftVolatility(volatilityPoints, timeProvider.GetUtcNow(), decidedBy, legInputs.Count > 0 ? legInputs : null);
        await NotifyAsync();
    }

    private async Task AddExactShiftAsync(string chainKey, IReadOnlyList<Guid> optionIds, double volatilityPoints)
    {
        if (volatilityPoints == 0 || optionIds.Count == 0)
        {
            return;
        }

        IReadOnlyList<ShiftedTheoreticalValue> exact;
        try
        {
            exact = await GrainFactory.GetGrain<IOptionChainGrain>(chainKey).ValueWithVolatilityShiftAsync(optionIds, volatilityPoints);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogExactShiftUnavailable(exception, chainKey);
            return;
        }

        legInputs = [with(legInputs)];
        foreach (var value in exact.Where(value => legInputs.ContainsKey(value.OptionId)))
        {
            legInputs[value.OptionId] = legInputs[value.OptionId].WithExactShift(volatilityPoints, value.TheoreticalValue);
        }
    }

    public async Task PriceManuallyAsync(decimal? bid, decimal? ask, string decidedBy)
    {
        OpenStream().PriceManually(bid, ask, timeProvider.GetUtcNow(), decidedBy);
        await NotifyAsync();
    }

    public async Task PriceByLegAsync(LegQuoteLine[] legs, string decidedBy)
    {
        OpenStream().PriceByLeg([.. legs.Select(leg => new LegQuote(leg.OptionId, leg.Bid, leg.Ask))], timeProvider.GetUtcNow(), decidedBy);
        await NotifyAsync();
    }

    public async Task PullAsync(string decidedBy)
    {
        OpenStream().Pull(timeProvider.GetUtcNow(), decidedBy);
        await NotifyAsync();
    }

    public async Task ResumeAsync(string decidedBy)
    {
        OpenStream().Resume(timeProvider.GetUtcNow(), decidedBy);
        await NotifyAsync();
    }

    public async Task RejectAsync(string reason, string decidedBy)
    {
        if (OpenStream().Reject(reason, timeProvider.GetUtcNow(), decidedBy))
        {
            LogRejected(stream!.RequestId, decidedBy);
        }

        await NotifyAsync();
    }

    public void Dispose() => pricingFeed?.Dispose();

    [LoggerMessage(Level = LogLevel.Information, Message = "Stream {RequestId} restored as {Status} with {UnpublishedLegs} trade legs still to publish")]
    private partial void LogRestored(Guid requestId, string status, int unpublishedLegs);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Reminder of the unpublished legs of {RequestId} could not be removed; it will remove itself at its next tick")]
    private partial void LogReminderKept(Exception exception, Guid requestId);

    private double? deltaOfTheRule;
    private AutoPricingRules? autoPricingRules;
    private string? clientTier;
    private DeskQuotingStatus? deskStatus;
    private DateTimeOffset deskStatusReadAt;

    private bool IsAroundAnEvent() => options.Value.EventWindow.Holds(economicEvents.ScheduledEvents, timeProvider.GetUtcNow());

    private void ApplyTheRuleOfTheMoment(QuoteStream followedStream)
    {
        if (autoPricingRules is null
            || !followedStream.IsPricedOnlyBy(AutoPricingRulesAuthor)
            || PricingOfTheMoment(autoPricingRules, followedStream) is not { } ruled
            || ruled == followedStream.AutomaticPricing)
        {
            return;
        }

        followedStream.AdjustAutomaticPricing(ruled, timeProvider.GetUtcNow(), AutoPricingRulesAuthor);
    }

    private AutomaticPricing? PricingOfTheMoment(AutoPricingRules rules, QuoteStream followedStream)
    {
        if (followedStream.Strategy.Legs.Count != 1)
        {
            return rules.PricingFor(followedStream.Option.UnderlyingSymbol, followedStream.Quantity, clientTier: clientTier, isAroundAnEvent: IsAroundAnEvent());
        }

        if (!legInputs.TryGetValue(followedStream.Option.OptionId, out var inputs) || !double.IsFinite(inputs.Conditions.Delta))
        {
            return null;
        }

        deltaOfTheRule ??= inputs.Conditions.Delta;
        var inventory = deskStatus is { } desk
            ? new DeskInventory(
                desk.Exposure?.FirstOrDefault(exposure => string.Equals(exposure.UnderlyingSymbol, followedStream.Option.UnderlyingSymbol, StringComparison.OrdinalIgnoreCase))?.DollarDelta ?? 0m,
                desk.MaximumNetDollarDeltaPerUnderlying,
                inputs.Conditions.Delta,
                desk.NetVegaPerVolatilityPoint,
                desk.MaximumNetVegaPerVolatilityPoint,
                inputs.Conditions.Vega)
            : (DeskInventory?)null;
        return rules.PricingFor(followedStream.Option.UnderlyingSymbol, followedStream.Quantity, Math.Abs(deltaOfTheRule.Value), clientTier, inventory, IsAroundAnEvent());
    }

    private async Task<bool> FollowTheRuleWhenDueAsync()
    {
        var now = timeProvider.GetUtcNow();
        if (stream is not { IsOpen: true } open
            || autoPricingRules is null
            || !open.IsPricedOnlyBy(AutoPricingRulesAuthor)
            || now - deskStatusReadAt < options.Value.InventoryRefreshInterval)
        {
            return false;
        }

        deskStatusReadAt = now;
        try
        {
            deskStatus = await GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk).DescribeDeskAsync();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogInventoryUnread(exception, open.RequestId);
        }

        var pricing = open.AutomaticPricing;
        ApplyTheRuleOfTheMoment(open);
        return pricing != open.AutomaticPricing;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Desk inventory could not be read for {RequestId}; its price keeps its last lean")]
    private partial void LogInventoryUnread(Exception exception, Guid requestId);

    private static Guid[] LegsOn(QuoteStream followedStream, string chainKey) =>
        [.. followedStream.Strategy.Legs
            .Select(leg => leg.Option)
            .Where(option => OptionChainGrainKey.For(option.UnderlyingSymbol, option.ExpiryDate) == chainKey)
            .Select(option => option.OptionId)];

    private QuoteStream OpenStream() =>
        stream ?? throw new QuoteStreamUnavailableException($"No stream was requested under {this.GetPrimaryKey()}.");

    private Task FollowTheoreticalValuesAsync(CancellationToken cancellationToken) =>
        Task.WhenAll(stream!.Strategy.ChainsOfItsLegs().Select(chain => FollowChainAsync(OptionChainGrainKey.For(chain.UnderlyingSymbol, chain.ExpiryDate), cancellationToken)));

    private async Task FollowChainAsync(string chainKey, CancellationToken cancellationToken)
    {
        var followedStream = stream!;
        while (!cancellationToken.IsCancellationRequested && followedStream.IsOpen)
        {
            try
            {
                await foreach (var update in GrainFactory.GetGrain<IOptionChainGrain>(chainKey).WatchOptionsAsync(LegsOn(followedStream, chainKey), cancellationToken))
                {
                    if (await StopsFollowingAfterAsync(followedStream, update))
                    {
                        break;
                    }
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException)
            {
                LogFeedInterrupted(exception, followedStream.RequestId);
                await Task.Delay(FeedRetryDelay, timeProvider, cancellationToken).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing | ConfigureAwaitOptions.ContinueOnCapturedContext);
            }
        }
    }

    private async Task<bool> StopsFollowingAfterAsync(QuoteStream followedStream, OptionChainTheoreticalValuesUpdate update)
    {
        if (RejectedForTermsTheChainDoesNotList(followedStream, update))
        {
            await NotifyAsync();
            return true;
        }

        var legsInThisUpdate = followedStream.Strategy.Legs
            .Select(leg => FindLine(update, leg.Option.OptionId))
            .OfType<OptionTheoreticalValueLine>()
            .ToArray();
        if (legsInThisUpdate.Length == 0)
        {
            return false;
        }

        legInputs = [with(legInputs)];
        foreach (var line in legsInThisUpdate)
        {
            legInputs[line.OptionId] = line.ToPricingInputs(update);
        }

        await AddExactShiftAsync(OptionChainGrainKey.For(update.UnderlyingSymbol, update.ExpiryDate), [.. legsInThisUpdate.Select(line => line.OptionId)], followedStream.VolatilityShift);
        ApplyTheRuleOfTheMoment(followedStream);

        var quoted = followedStream.CurrentQuote;
        var now = timeProvider.GetUtcNow();
        if (followedStream.Reprice(legInputs, now) is not null)
        {
            metrics.RecordRefreshDelay(update.UnderlyingSymbol, now - update.ValuedAt);
            await NotifyAsync();
        }
        else if (followedStream.CurrentQuote != quoted)
        {
            await NotifyAsync();
        }

        return false;
    }

    private bool RejectedForTermsTheChainDoesNotList(QuoteStream followedStream, OptionChainTheoreticalValuesUpdate update)
    {
        var rejected = false;
        foreach (var option in followedStream.Strategy.Legs.Select(leg => leg.Option).Where(option => option.UnderlyingSymbol == update.UnderlyingSymbol && option.ExpiryDate == update.ExpiryDate))
        {
            var listed = FindLine(update, option.OptionId) is { } line ? line.ToListedTerms() : (ListedTerms?)null;
            rejected |= followedStream.RejectUnlessListedAs(option.OptionId, listed, timeProvider.GetUtcNow());
        }

        return rejected;
    }

    private static OptionTheoreticalValueLine? FindLine(OptionChainTheoreticalValuesUpdate update, Guid optionId) =>
        update.Values.IndexOf(optionId) is var index and >= 0 ? update.Values.LineAt(index) : null;

    private async Task RefreshAsync(CancellationToken cancellationToken)
    {
        if (stream is null)
        {
            return;
        }

        if (latestView is not null && recordedViewSequence < viewSequence)
        {
            await RecordOnTheBlotterAsync();
        }

        var quoted = stream.CurrentQuote;
        var isRuledAgain = await FollowTheRuleWhenDueAsync();
        var republished = stream.Reprice(legInputs, timeProvider.GetUtcNow()) is not null || stream.CurrentQuote != quoted || isRuledAgain;
        if (unpublishedTrade is not null)
        {
            await PublishTradeAsync();
        }

        if (republished || shownStatus != stream.Status)
        {
            await NotifyAsync();
        }

        if (!stream.IsOpen && unpublishedTrade is null)
        {
            await SettleAsync();
        }
    }

    private async Task SettleAsync()
    {
        if (pricingFeed is { } feed)
        {
            await feed.CancelAsync();
            feed.Dispose();
            pricingFeed = null;
        }

        if (settledAt is null)
        {
            settledAt = timeProvider.GetUtcNow();
            await PersistIfChangedAsync();
        }

        await SampleTheMarkOutWhenDueAsync();
        await ArchiveHistoryAsync();
        if (historyArchived && timeProvider.GetUtcNow() - settledAt >= options.Value.SettledStreamRetention)
        {
            DeactivateOnIdle();
        }
    }

    private async Task ArchiveHistoryAsync()
    {
        if (historyArchived
            || stream is not { } settled
            || settledAt is not { } at
            || !options.Value.MarkOut.IsComplete(settled.Trade, markOuts, timeProvider.GetUtcNow()))
        {
            return;
        }

        try
        {
            var request = settled.Snapshot();
            await publisher.PublishIdempotentlyAsync(QuotingTopics.RequestsSettled, request.RequestId.ToString(), request.RequestId.ToString(), request.ToSettledEvent(at, markOuts), CancellationToken.None);
            historyArchived = true;
            await PersistIfChangedAsync();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogHistoryArchivingDeferred(exception, settled.RequestId);
        }
    }

    private async Task SampleTheMarkOutWhenDueAsync()
    {
        if (stream is not { Trade: { } trade } traded
            || historyArchived
            || options.Value.MarkOut.NextHorizonDue(trade, markOuts, timeProvider.GetUtcNow()) is not { } horizon)
        {
            return;
        }

        var legMids = new Dictionary<Guid, decimal>();
        foreach (var chain in traded.Strategy.ChainsOfItsLegs())
        {
            var chainKey = OptionChainGrainKey.For(chain.UnderlyingSymbol, chain.ExpiryDate);
            using var reading = new CancellationTokenSource(MarkOutReadTimeout, timeProvider);
            try
            {
                await using var updates = GrainFactory.GetGrain<IOptionChainGrain>(chainKey)
                    .WatchOptionsAsync(LegsOn(traded, chainKey), reading.Token)
                    .GetAsyncEnumerator(reading.Token);
                if (await updates.MoveNextAsync())
                {
                    var update = updates.Current;
                    foreach (var leg in traded.Strategy.Legs)
                    {
                        if (FindLine(update, leg.Option.OptionId) is { } line && MarkOut.MidOf(line.ToPricingInputs(update)) is { } mid)
                        {
                            legMids[leg.Option.OptionId] = mid;
                        }
                    }
                }
            }
            catch (Exception exception) when (exception is not OperationCanceledException || reading.IsCancellationRequested)
            {
                LogMarkOutUnread(exception, traded.RequestId, (long)horizon.TotalMilliseconds);
                return;
            }
        }

        if (MarkOut.PackageMidOf(traded.Strategy, legMids) is not { } packageMid)
        {
            return;
        }

        markOuts.Add(MarkOut.PointOf(trade, horizon, packageMid, timeProvider.GetUtcNow()));
        await PersistIfChangedAsync();
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Market of {RequestId} not read for its {HorizonInMilliseconds} ms mark-out; next refresh tries again")]
    private partial void LogMarkOutUnread(Exception exception, Guid requestId, long horizonInMilliseconds);

    private async Task KeepTheArchivedJournalForItsRetentionAsync()
    {
        try
        {
            await journalRetention.KeepForAsync(this.GetGrainId(), options.Value.ArchivedRequestRetention);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogJournalRetentionDeferred(exception, stream!.RequestId);
        }
    }

    private Task PublishTradeAsync()
    {
        if (tradePublication is not { IsCompleted: false })
        {
            tradePublication = PublishUnpublishedFillsAsync();
        }

        return tradePublication;
    }

    private async Task PublishUnpublishedFillsAsync()
    {
        if (journalBehind || unpublishedTrade is not { } trade || !IsJournaled(trade))
        {
            return;
        }

        using var publication = tradeTraceContext is { } traceContext
            ? TraceContextPropagation.StartProducerActivity(QuotingTopics.TradesExecuted, traceContext)
            : null;
        try
        {
            while (unpublishedFills.TryPeek(out var fill))
            {
                await publisher.PublishIdempotentlyAsync(QuotingTopics.TradesExecuted, trade.RequestId.ToString(), fill.LegTradeId.ToString(), trade.ToEvent(fill), CancellationToken.None);
                unpublishedFills.Dequeue();
                await PersistIfChangedAsync();
            }

            unpublishedTrade = null;
            tradeTraceContext = null;
            await StopRemindingAsync();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogTradePublicationDeferred(exception, trade.TradeId);
        }
    }

    public async Task ReceiveReminder(string reminderName, TickStatus status)
    {
        if (reminderName != UnpublishedLegsReminder)
        {
            return;
        }

        if (unpublishedTrade is null)
        {
            await StopRemindingAsync();
            return;
        }

        await PublishTradeAsync();
    }

    private Task<IGrainReminder> RemindUntilTheLegsArePublishedAsync() =>
        this.RegisterOrUpdateReminder(UnpublishedLegsReminder, options.Value.UnpublishedLegsRetry, options.Value.UnpublishedLegsRetry, CancellationToken.None);

    private async Task<bool> IsRemindedOfItsLegsAsync()
    {
        try
        {
            await RemindUntilTheLegsArePublishedAsync();
            return true;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogReminderRefused(exception, stream!.RequestId);
            return false;
        }
    }

    private async Task StopRemindingAsync()
    {
        try
        {
            if (await this.GetReminder(UnpublishedLegsReminder, CancellationToken.None) is { } reminder)
            {
                await this.UnregisterReminder(reminder, CancellationToken.None);
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogReminderKept(exception, stream?.RequestId ?? Guid.Empty);
        }
    }

    private void StartQuoting()
    {
        var settings = options.Value;
        pricingFeed = new CancellationTokenSource();
        _ = FollowTheoreticalValuesAsync(pricingFeed.Token);
        this.RegisterGrainTimer(RefreshAsync, new GrainTimerCreationOptions(settings.RefreshInterval, settings.RefreshInterval) { KeepAlive = true });
    }

    private (int Decisions, QuoteStreamStatus Status, long Version, int Unpublished, bool Settled, bool Archived, int MarkOuts) ShapeOf(QuoteStream current) =>
        (current.Decisions.Count, current.Status, current.Snapshot().LastPublishedVersion, unpublishedFills.Count, settledAt.HasValue, historyArchived, markOuts.Count);

    private bool IsJournaled(Trade trade) => journaledTrade?.TradeId == trade.TradeId;

    private async Task PersistIfChangedAsync()
    {
        if (stream is not { } current || persistedShape == ShapeOf(current))
        {
            return;
        }

        if (journalBehind)
        {
            throw new IOException($"The request {current.RequestId} is being reloaded from its journal, which missed a change.");
        }

        var (writtenShape, writtenTrade) = (ShapeOf(current), current.Trade);

        var snapshot = current.Snapshot();
        journaledRequest.Value = snapshot with { Decisions = [] };
        QuoteStreamJournal.AppendNewDecisions(journaledDecisions, snapshot.Decisions);
        journaledUnpublishedLegs.Value = [.. unpublishedFills.Select(fill => fill.LegTradeId)];
        journaledSettledAt.Value = settledAt;
        journaledHistoryArchived.Value = historyArchived;
        for (var index = journaledMarkOuts.Count; index < markOuts.Count; index++)
        {
            journaledMarkOuts.Add(markOuts[index]);
        }

        try
        {
            await WriteStateAsync(CancellationToken.None);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            LogJournalBehind(exception, current.RequestId);
            journalBehind = true;
            DeactivateOnIdle();
            throw;
        }

        persistedShape = writtenShape;
        journaledTrade = writtenTrade;
        if (historyArchived)
        {
            await KeepTheArchivedJournalForItsRetentionAsync();
        }
    }

    private async Task NotifyAsync()
    {
        await ShowLatestViewAsync();
        await RecordOnTheBlotterAsync();
    }

    private async Task ShowLatestViewAsync()
    {
        await PersistIfChangedAsync();
        var current = stream!;
        latestView = current.ToView(current.Strategy.PackageInputs(legInputs));
        shownStatus = current.Status;
        viewSequence++;
        var signal = viewChanged;
        viewChanged = NewSignal();
        signal.TrySetResult();
    }

    private async Task RecordOnTheBlotterWithoutWaitingAsync()
    {
        try
        {
            await RecordOnTheBlotterAsync();
        }
        catch (Exception exception)
        {
            LogBlotterRecordDeferred(exception, stream!.RequestId);
        }
    }

    private Task RecordOnTheBlotterAsync()
    {
        if (blotterRecording.IsCompleted)
        {
            blotterRecording = RecordUntilTheBlotterHasTheLatestViewAsync();
        }

        return blotterRecording;
    }

    private async Task RecordUntilTheBlotterHasTheLatestViewAsync()
    {
        while (recordedViewSequence < viewSequence)
        {
            var sequenceSent = viewSequence;
            await GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk).RecordAsync(latestView!);
            recordedViewSequence = sequenceSent;
        }
    }

    private static TaskCompletionSource NewSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);

    [LoggerMessage(Level = LogLevel.Information, Message = "Stream {RequestId} opened for {ClientId} on {UnderlyingSymbol}, quantity {Quantity}")]
    private partial void LogOpened(Guid requestId, string clientId, string underlyingSymbol, decimal quantity);

    [LoggerMessage(Level = LogLevel.Information, Message = "Stream {RequestId} traded: client {Side} {Quantity} at {Price}")]
    private partial void LogTraded(Guid requestId, string side, decimal quantity, decimal price);

    [LoggerMessage(Level = LogLevel.Information, Message = "Stream {RequestId} rejected by {DecidedBy}")]
    private partial void LogRejected(Guid requestId, string decidedBy);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Theoretical values of stream {RequestId} interrupted, following again")]
    private partial void LogFeedInterrupted(Exception exception, Guid requestId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "History of request {RequestId} not archived yet, retrying")]
    private partial void LogHistoryArchivingDeferred(Exception exception, Guid requestId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Retention of the journal of request {RequestId} not set yet, retrying at its next write")]
    private partial void LogJournalRetentionDeferred(Exception exception, Guid requestId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Blotter not told about stream {RequestId} yet, retrying with the next refresh")]
    private partial void LogBlotterRecordDeferred(Exception exception, Guid requestId);

    [LoggerMessage(Level = LogLevel.Error, Message = "Journal of stream {RequestId} could not be written, deactivating so it reloads from what the journal holds")]
    private partial void LogJournalBehind(Exception exception, Guid requestId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The reminder of stream {RequestId} could not be registered, so its trade is refused")]
    private partial void LogReminderRefused(Exception exception, Guid requestId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Trade {TradeId} not published yet, retrying")]
    private partial void LogTradePublicationDeferred(Exception exception, Guid tradeId);

    [LoggerMessage(Level = LogLevel.Warning, Message = "The engine could not value the shifted volatility of {ChainKey}; the request keeps the first order shift through vega")]
    private partial void LogExactShiftUnavailable(Exception exception, string chainKey);
}
