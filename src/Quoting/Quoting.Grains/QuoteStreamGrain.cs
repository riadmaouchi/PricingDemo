using System.Diagnostics;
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

namespace Quoting.Grains;

[Reentrant]
public sealed partial class QuoteStreamGrain(
    RequestKeeping keeping,
    IOptions<QuotingGrainOptions> options,
    IMessagePublisher publisher,
    RuledPricing rules,
    IContractMultipliers contractMultipliers,
    QuotingMetrics metrics,
    [FromKeyedServices(MarketClock.Key)] TimeProvider timeProvider,
    ILogger<QuoteStreamGrain> logger) : Grain, IQuoteStreamGrain, IRemindable, IDisposable
{
    public const string UnpublishedLegsReminder = "unpublished-trade-legs";

    private static readonly TimeSpan FeedRetryDelay = TimeSpan.FromSeconds(1);
    private const string DeskHalted = "DeskHalted";

    private QuoteStream? stream;
    private Dictionary<Guid, OptionPricingInputs> legInputs = [];
    private RequestViews Views => field ??= new RequestViews(GrainFactory);

    private ChainsOfARequest Chains => field ??= new ChainsOfARequest(GrainFactory, options.Value.TradeStressTimeout, timeProvider, logger);

    private Trade? unpublishedTrade;
    private Trade? journaledTrade;
    private Queue<LegFill> unpublishedFills = new();
    private Task? tradePublication;
    private bool journalBehind;

    public const string TradeNotRecorded = AcceptanceOutcome.NotRecorded;
    private ActivityContext? tradeTraceContext;
    private CancellationTokenSource? pricingFeed;
    private DateTimeOffset? settledAt;
    private bool historyArchived;
    private (int Decisions, QuoteStreamStatus Status, long Version, int Unpublished, bool Settled, bool Archived, int MarkOuts, string? HandledBy)? persistedShape;
    private readonly List<MarkOutPoint> markOuts = [];

    public async Task<QuoteStreamView> OpenAsync(StreamRequest request)
    {
        if (stream is not null)
        {
            return Views.Latest!;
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
        await rules.PriceFirstAsync(stream);
        StartQuoting();
        LogOpened(stream.RequestId, stream.ClientId, stream.Option.UnderlyingSymbol, stream.Quantity);
        await NotifyAsync();
        return Views.Latest!;
    }

    public override async Task OnActivateAsync(CancellationToken cancellationToken)
    {
        if (keeping.Recall() is not { } kept)
        {
            return;
        }

        stream = QuoteStream.Restore(kept.Request, options.Value.QuoteValidity, options.Value.MarketDataTolerance);
        stream.RecordRestoration(timeProvider.GetUtcNow());
        settledAt = kept.SettledAt;
        historyArchived = kept.HistoryArchived;
        markOuts.AddRange(kept.MarkOuts);
        var unpublished = kept.UnpublishedLegs.ToHashSet();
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
        OpenStream();
        await foreach (var view in Views.WatchUntilClosedAsync(cancellationToken))
        {
            yield return view;
        }
    }

    public Task<QuoteStreamView> DescribeAsync()
    {
        var current = OpenStream();
        return journalBehind ? throw ReloadedFromItsJournal(current) : Task.FromResult(Views.Latest!);
    }

    public async Task<TradeRiskView?> DescribeTradeRiskAsync()
    {
        var current = OpenStream();
        if (!current.IsOpen)
        {
            return null;
        }

        var changesPerUnit = await Chains.ChangesPerUnitUnderStressAsync(current, ClientSide.Buy);
        var afterEachSide = await Task.WhenAll(new[] { ClientSide.Buy, ClientSide.Sell }.Select(side => RiskAfterAsync(current, side, changesPerUnit)));
        return new TradeRiskView(afterEachSide[0], afterEachSide[1]);
    }

    private async Task<RiskAfterTrade> RiskAfterAsync(QuoteStream current, ClientSide side, IReadOnlyDictionary<Guid, double[]> changesPerUnit)
    {
        var refusalOfTheTrade = current.CurrentQuote?.PriceFor(side) is { } price ? options.Value.RiskLimits.RefusalOfTrade(current.ExposureAt(price)) : null;
        var after = await GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk)
            .DescribeRiskAfterAsync(current.Strategy.FirstOption.UnderlyingSymbol, QuoteStreamMapping.DeskTradeOf(current, side, current.Quantity, changesPerUnit));
        return refusalOfTheTrade is { } refusal ? after with { Refusal = refusal.ToString() } : after;
    }

    public Task<AcceptanceOutcome> AcceptAsync(long quoteVersion, string side, decimal? seenPrice) =>
        AcceptQuantityAsync(quoteVersion, side, seenPrice, null);

    public Task<AcceptanceOutcome> AcceptPartAsync(long quoteVersion, string side, decimal? seenPrice, decimal quantity) =>
        AcceptQuantityAsync(quoteVersion, side, seenPrice, quantity);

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
        var changesPerUnit = await Chains.ChangesPerUnitUnderStressAsync(current, clientSide);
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
            return new AcceptanceOutcome(false, await IsRefusalRecordedAsync() ? acceptance.Rejection.ToString() : AcceptanceOutcome.Unconfirmed, null, null);
        }

        unpublishedTrade = trade;
        unpublishedFills = new Queue<LegFill>(current.LegFills);
        tradeTraceContext = Activity.Current?.Context;
        try
        {
            await PersistIfChangedAsync();
        }
        catch (Exception)
        {
            await blotter.KeepExposureOfUnconfirmedTradeAsync(current.RequestId, deskGreeks);
            return new AcceptanceOutcome(false, AcceptanceOutcome.Unconfirmed, null, null);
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

        if (await Chains.ExactlyShiftedAsync(chainKey, optionIds, volatilityPoints) is not { } exact)
        {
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

    public async Task AssignAsync(string? trader, string decidedBy)
    {
        OpenStream().Assign(trader, timeProvider.GetUtcNow(), decidedBy);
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
                await foreach (var update in Chains.WatchLegsAsync(followedStream, chainKey, cancellationToken))
                {
                    if (await StopsFollowingAfterAsync(followedStream, update))
                    {
                        break;
                    }
                }
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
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
            .Select(leg => ChainsOfARequest.LineOf(update, leg.Option.OptionId))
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
        rules.Reprices(followedStream, legInputs);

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
            var listed = ChainsOfARequest.LineOf(update, option.OptionId) is { } line ? line.ToListedTerms() : (ListedTerms?)null;
            rejected |= followedStream.RejectUnlessListedAs(option.OptionId, listed, timeProvider.GetUtcNow());
        }

        return rejected;
    }

    private async Task RefreshAsync(CancellationToken cancellationToken)
    {
        if (stream is null)
        {
            return;
        }

        if (Views.IsAheadOfTheBlotter)
        {
            await Views.RecordOnTheBlotterAsync();
        }

        var quoted = stream.CurrentQuote;
        var isRuledAgain = await rules.ReadTheDeskWhenDueAsync(stream) && rules.Reprices(stream, legInputs);
        var republished = stream.Reprice(legInputs, timeProvider.GetUtcNow()) is not null || stream.CurrentQuote != quoted || isRuledAgain;
        if (unpublishedTrade is not null)
        {
            await PublishTradeAsync();
        }

        if (republished || Views.ShownStatus != stream.Status)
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
        catch (Exception exception)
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

        if (await Chains.MidsOfTheLegsAsync(traded, horizon) is not { } legMids)
        {
            return;
        }

        if (MarkOut.PackageMidOf(traded.Strategy, legMids) is not { } packageMid)
        {
            return;
        }

        markOuts.Add(MarkOut.PointOf(trade, horizon, packageMid, timeProvider.GetUtcNow()));
        await PersistIfChangedAsync();
    }

    private async Task KeepTheArchivedJournalForItsRetentionAsync()
    {
        try
        {
            await keeping.KeepOnlyForAsync(options.Value.ArchivedRequestRetention);
        }
        catch (Exception exception)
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
        catch (Exception exception)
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
        catch (Exception exception)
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
        catch (Exception exception)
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

    private (int Decisions, QuoteStreamStatus Status, long Version, int Unpublished, bool Settled, bool Archived, int MarkOuts, string? HandledBy) ShapeOf(QuoteStream current) =>
        (current.Decisions.Count, current.Status, current.Snapshot().LastPublishedVersion, unpublishedFills.Count, settledAt.HasValue, historyArchived, markOuts.Count, current.HandledBy);

    private static IOException ReloadedFromItsJournal(QuoteStream request) =>
        new($"The request {request.RequestId} is being reloaded from its journal, which missed a change.");

    private async Task<bool> IsRefusalRecordedAsync()
    {
        try
        {
            await NotifyAsync();
            return true;
        }
        catch (IOException)
        {
            return false;
        }
    }

    private bool IsJournaled(Trade trade) => journaledTrade?.TradeId == trade.TradeId;

    private async Task PersistIfChangedAsync()
    {
        if (stream is not { } current || persistedShape == ShapeOf(current))
        {
            return;
        }

        if (journalBehind)
        {
            throw ReloadedFromItsJournal(current);
        }

        var (writtenShape, writtenTrade) = (ShapeOf(current), current.Trade);
        try
        {
            await keeping.KeepAsync(new KeptRequest(current.Snapshot(), [.. unpublishedFills.Select(fill => fill.LegTradeId)], settledAt, historyArchived, [.. markOuts]));
        }
        catch (Exception exception)
        {
            LogJournalBehind(exception, current.RequestId);
            journalBehind = true;
            DeactivateOnIdle();
            throw ReloadedFromItsJournal(current);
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
        await Views.RecordOnTheBlotterAsync();
    }

    private async Task ShowLatestViewAsync()
    {
        await PersistIfChangedAsync();
        var current = stream!;
        Views.Show(current.ToView(current.Strategy.PackageInputs(legInputs)), current.Status);
    }

    private async Task RecordOnTheBlotterWithoutWaitingAsync()
    {
        try
        {
            await Views.RecordOnTheBlotterAsync();
        }
        catch (Exception exception)
        {
            LogBlotterRecordDeferred(exception, stream!.RequestId);
        }
    }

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
}
