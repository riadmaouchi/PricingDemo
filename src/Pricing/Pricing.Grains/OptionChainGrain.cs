using System.Runtime.CompilerServices;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Orleans.Concurrency;
using Pricing.Contracts;
using Pricing.Entities;
using Pricing.UseCases;

namespace Pricing.Grains;

[Reentrant]
public sealed class OptionChainGrain(
    OpenOptionChainPricingSheet openPricingSheet,
    [FromKeyedServices(MarketClock.Key)] TimeProvider timeProvider,
    PricingEngineMetrics metrics,
    IOptions<PricingGrainOptions> options) : Grain, IOptionChainGrain
{
    private OptionChainKey chainKey;
    private OptionChainPricingSheet? pricingSheet;
    private OptionChainTheoreticalValuesUpdate? latestUpdate;
    private TaskCompletionSource revaluationSignal = NewRevaluationSignal();
    private int watcherCount;
    private bool isFollowingUnderlying;
    private readonly RevaluationSchedule revaluation = new(options.Value.TimeDecayRevaluationInterval);
    private DateTimeOffset lastSmileReportedAt;

    public override async Task OnActivateAsync(CancellationToken cancellationToken)
    {
        chainKey = OptionChainKey.Parse(this.GetPrimaryKeyString());
        pricingSheet = await OpenPricingSheetAsync(cancellationToken);
        if (pricingSheet is not null)
        {
            var marks = await GrainFactory.GetGrain<IDeskVolatilityMarksGrain>(chainKey.UnderlyingSymbol).DescribeAsync(chainKey.ExpiryDate);
            pricingSheet.ApplyDeskMarks(new DeskVolatilityMarks(marks.AtTheMoneyShift, marks.SkewShift), marks.Version);
        }

        var revaluationInterval = options.Value.RevaluationInterval;
        this.RegisterGrainTimer(RevalueAtTheRevaluationRateAsync, revaluationInterval, revaluationInterval);
        this.RegisterGrainTimer(KeepFollowingTheUnderlyingAsync, options.Value.FollowRenewalInterval, options.Value.FollowRenewalInterval);
    }

    public async IAsyncEnumerable<OptionChainTheoreticalValuesUpdate> WatchOptionsAsync(
        Guid[] optionIds,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var update in WatchTheoreticalValuesAsync(cancellationToken))
        {
            yield return update with { Values = update.Values.Only(optionIds) };
        }
    }

    public async IAsyncEnumerable<OptionChainTheoreticalValuesUpdate> WatchTheoreticalValuesAsync(
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (pricingSheet is null)
        {
            yield break;
        }

        watcherCount++;
        metrics.RecordWatcherJoined(chainKey.UnderlyingSymbol);
        try
        {
            await FollowUnderlyingWhenFirstWatcherAsync();
            if (revaluation.HasUnrevaluedChange)
            {
                RevalueAndSignalWatchers();
            }

            long lastDeliveredSequence = 0;
            while (!cancellationToken.IsCancellationRequested)
            {
                var signal = revaluationSignal.Task;
                if (latestUpdate is { } update && update.Sequence > lastDeliveredSequence)
                {
                    lastDeliveredSequence = update.Sequence;
                    yield return update;
                    continue;
                }

                await signal.WaitAsync(cancellationToken);
            }
        }
        finally
        {
            watcherCount--;
            metrics.RecordWatcherLeft(chainKey.UnderlyingSymbol);
            await UnfollowUnderlyingWhenLastWatcherLeftAsync();
        }
    }

    public async Task RefreshListedChainAsync()
    {
        var previousSheet = pricingSheet;
        var refreshedSheet = await OpenPricingSheetAsync(CancellationToken.None);
        if (refreshedSheet is null)
        {
            return;
        }

        if (previousSheet?.LatestSpot is { } spot)
        {
            refreshedSheet.QuoteSpot(spot);
        }

        if (previousSheet?.PricingParameters is { } parameters)
        {
            refreshedSheet.ApplyPricingParameters(parameters);
        }

        foreach (var (venue, venueQuotes) in previousSheet?.QuotesByVenue ?? new Dictionary<string, VenueOptionQuote[]>())
        {
            refreshedSheet.QuoteMarket(venue, previousSheet!.VenueQuotedAt(venue), venueQuotes, previousSheet.ForwardsByVenue.TryGetValue(venue, out var forward) ? forward : null);
        }

        if (previousSheet is not null)
        {
            refreshedSheet.ApplyDeskMarks(previousSheet.DeskMarks, previousSheet.DeskMarksVersion);
        }

        pricingSheet = refreshedSheet;
        MarkChanged();
    }

    public Task QuoteSpotAsync(double price, DateTimeOffset quotedAt)
    {
        pricingSheet?.QuoteSpot(new SpotQuote(price, quotedAt));
        MarkChanged();
        return Task.CompletedTask;
    }

    public Task QuoteMarketAsync(OptionChainMarketQuotes marketQuotes)
    {
        if (pricingSheet?.QuoteMarket(marketQuotes.Venue, marketQuotes.QuotedAt, marketQuotes.ToVenueQuotes(), marketQuotes.Forward?.ToVenueForward()) is true)
        {
            MarkChanged();
        }

        return Task.CompletedTask;
    }

    public Task ApplyDeskVolatilityMarksAsync(double atTheMoneyShift, double skewShift, long version)
    {
        if (pricingSheet?.ApplyDeskMarks(new DeskVolatilityMarks(atTheMoneyShift, skewShift), version) is true)
        {
            MarkChanged();
        }

        return Task.CompletedTask;
    }

    public Task<PricingInputsReading?> DescribePricingInputsAsync() =>
        Task.FromResult(pricingSheet?.DescribePricingInputs()?.ToReading());

    public Task<ChainOpportunitiesReading> DescribeOpportunitiesAsync(double edgeThresholdInTicks) =>
        Task.FromResult((pricingSheet?.OpportunitiesAt(timeProvider.GetUtcNow(), edgeThresholdInTicks, OptionMarketVenues.Names) ?? ChainOpportunities.None).ToReading());

    public Task<OptionRoutingReading?> DescribeRouteAsync(Guid optionId, bool isToBuy, decimal quantity) =>
        Task.FromResult(pricingSheet?.RouteAt(timeProvider.GetUtcNow(), optionId, isToBuy, quantity)?.ToReading());

    public Task<IReadOnlyList<ShiftedTheoreticalValue>> ValueWithVolatilityShiftAsync(IReadOnlyList<Guid> optionIds, double shiftInVolatilityPoints)
    {
        IReadOnlyList<ShiftedTheoreticalValue> values =
        [
            .. optionIds
                .Select(optionId => (optionId, Value: pricingSheet?.ValueWithVolatilityShift(optionId, shiftInVolatilityPoints)))
                .Where(entry => entry.Value is not null)
                .Select(entry => new ShiftedTheoreticalValue(entry.optionId, entry.Value!.Value)),
        ];
        return Task.FromResult(values);
    }

    public Task<OptionValuationReading?[]> ValueAtVolatilitiesAsync(OptionAtVolatility[] optionsAtVolatility) =>
        Task.FromResult(Array.ConvertAll(optionsAtVolatility, option => pricingSheet?.ValuationAtVolatility(option.OptionId, option.Volatility) is { } valuation
            ? new OptionValuationReading(valuation.TheoreticalValue, valuation.Delta, valuation.Gamma, valuation.Vega, valuation.Theta)
            : null));

    public Task<IReadOnlyList<StressedTheoreticalValue>> ValueUnderStressAsync(IReadOnlyList<Guid> optionIds, IReadOnlyList<MarketMoveLine> moves)
    {
        IReadOnlyList<StressedTheoreticalValue> values =
        [
            .. optionIds
                .Select(optionId => (optionId, Value: pricingSheet?.ValueAfterMove(optionId, 0, 0)))
                .Where(entry => entry.Value is not null)
                .Select(entry => new StressedTheoreticalValue(
                    entry.optionId,
                    entry.Value!.Value,
                    [.. moves.Select(move => pricingSheet!.ValueAfterMove(entry.optionId, move.SpotMoveInPercent, move.VolatilityMoveInPoints) ?? double.NaN)])),
        ];
        return Task.FromResult(values);
    }

    public Task ApplyPricingParametersAsync(UnderlyingPricingParametersUpdate pricingParameters)
    {
        pricingSheet?.ApplyPricingParameters(pricingParameters.ToPricingParameters().ForExpiry(chainKey.ExpiryDate));
        MarkChanged();
        return Task.CompletedTask;
    }

    private void MarkChanged()
    {
        revaluation.MarkChanged();
        if (latestUpdate is null && watcherCount > 0)
        {
            RevalueAndSignalWatchers();
        }
    }

    private Task RevalueAtTheRevaluationRateAsync(CancellationToken cancellationToken)
    {
        if (watcherCount > 0 && revaluation.IsDueAt(timeProvider.GetUtcNow()))
        {
            RevalueAndSignalWatchers();
        }

        return Task.CompletedTask;
    }

    private void RevalueAndSignalWatchers()
    {
        var startedAt = timeProvider.GetTimestamp();
        var valuationTime = timeProvider.GetUtcNow();
        revaluation.RevaluedAt(valuationTime);
        if (pricingSheet?.Revalue(valuationTime) is not { } theoreticalValues)
        {
            return;
        }

        latestUpdate = pricingSheet.ToUpdate(theoreticalValues);
        metrics.RecordRevaluation(chainKey.UnderlyingSymbol, timeProvider.GetElapsedTime(startedAt), valuationTime - theoreticalValues.Spot.QuotedAt);
        var signalToComplete = revaluationSignal;
        revaluationSignal = NewRevaluationSignal();
        signalToComplete.TrySetResult();
        ReportSmileToTheUnderlyingWhenDue(valuationTime);
    }

    private void ReportSmileToTheUnderlyingWhenDue(DateTimeOffset valuationTime)
    {
        if (pricingSheet?.LatestSmile is not { } smile || valuationTime - lastSmileReportedAt < options.Value.VolatilitySurfaceComparisonInterval)
        {
            return;
        }

        lastSmileReportedAt = valuationTime;
        var observations = pricingSheet.LatestSmileObservations;
        var report = new ChainSmileReport(
            valuationTime,
            smile.YearsToExpiry,
            smile.Forward,
            smile.Level,
            smile.WingSlope,
            smile.Skew,
            smile.Shift,
            smile.Curvature,
            smile.RootMeanSquareError,
            [.. observations.ToArray().Select(observation => observation.Strike)],
            [.. observations.ToArray().Select(observation => observation.Volatility)],
            [.. observations.ToArray().Select(observation => observation.Weight)],
            [.. pricingSheet.LatestSmileSpreads.ToArray().Select(spread => spread.Bid)],
            [.. pricingSheet.LatestSmileSpreads.ToArray().Select(spread => spread.Ask)]);
        _ = GrainFactory.GetGrain<IUnderlyingGrain>(chainKey.UnderlyingSymbol).ReportChainSmileAsync(chainKey.ExpiryDate, report);
    }

    private async Task FollowUnderlyingWhenFirstWatcherAsync()
    {
        if (isFollowingUnderlying)
        {
            return;
        }

        isFollowingUnderlying = true;
        await UnderlyingGrain().FollowOptionChainAsync(chainKey.ExpiryDate);
    }

    private Task KeepFollowingTheUnderlyingAsync(CancellationToken cancellationToken) =>
        watcherCount > 0 && isFollowingUnderlying
            ? UnderlyingGrain().KeepFollowingOptionChainAsync(chainKey.ExpiryDate)
            : Task.CompletedTask;

    private async Task UnfollowUnderlyingWhenLastWatcherLeftAsync()
    {
        if (watcherCount > 0 || !isFollowingUnderlying)
        {
            return;
        }

        isFollowingUnderlying = false;
        await UnderlyingGrain().UnfollowOptionChainAsync(chainKey.ExpiryDate);
        DeactivateOnIdle();
    }

    private async Task<OptionChainPricingSheet?> OpenPricingSheetAsync(CancellationToken cancellationToken)
    {
        try
        {
            return await openPricingSheet.ExecuteAsync(chainKey, options.Value.SpotStalenessThreshold, cancellationToken);
        }
        catch (PricingReferenceDataUnavailableException exception)
        {
            throw new ReferenceDataUnavailableException(exception.Message);
        }
    }

    private IUnderlyingGrain UnderlyingGrain() => GrainFactory.GetGrain<IUnderlyingGrain>(chainKey.UnderlyingSymbol);

    private static TaskCompletionSource NewRevaluationSignal() => new(TaskCreationOptions.RunContinuationsAsynchronously);
}
