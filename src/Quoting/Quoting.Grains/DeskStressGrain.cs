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
public sealed partial class DeskStressGrain(
    [FromKeyedServices(MarketClock.Key)] TimeProvider timeProvider,
    IOptions<QuotingGrainOptions> options,
    IContractMultipliers contractMultipliers,
    IMarketDayHistory marketDays,
    ILogger<DeskStressGrain> logger) : Grain, IDeskStressGrain
{
    private const int OptionsValuedInOneCall = 20;
    private static readonly StressGrid Grid = StressGrid.Default;

    private DeskStressView? latest;
    private Task<DeskStressView>? measuring;
    private ValueAtRiskView? latestValueAtRisk;
    private Task<ValueAtRiskView>? measuringValueAtRisk;
    private readonly Dictionary<string, (DateTimeOffset ReadAt, IReadOnlyList<MarketDayMove> Moves)> movesByUnderlying = new(StringComparer.Ordinal);

    public Task<DeskStressView> MeasureAsync()
    {
        if (latest is { } known && timeProvider.GetUtcNow() - known.MeasuredAt < options.Value.StressMeasureInterval)
        {
            return Task.FromResult(known);
        }

        if (measuring is not { IsCompleted: false })
        {
            measuring = MeasureNowAsync();
        }

        return measuring;
    }

    public Task<ValueAtRiskView> MeasureValueAtRiskAsync()
    {
        if (latestValueAtRisk is { } known && timeProvider.GetUtcNow() - known.MeasuredAt < options.Value.ValueAtRiskMeasureInterval)
        {
            return Task.FromResult(known);
        }

        if (measuringValueAtRisk is not { IsCompleted: false })
        {
            measuringValueAtRisk = MeasureValueAtRiskNowAsync();
        }

        return measuringValueAtRisk;
    }

    public async Task<StressHedgesView?> ProposeHedgesAsync(string underlyingSymbol)
    {
        var measuringNow = MeasureAsync();
        var readingSpot = GrainFactory.GetGrain<IUnderlyingGrain>(underlyingSymbol).DescribeCompositeSpotAsync();
        var held = await GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk).DescribeHoldingsAsync();
        StressedChain[] chains = [.. held.Where(chain => chain.UnderlyingSymbol == underlyingSymbol).Select(QuoteStreamMapping.ToStressedChain)];
        var stress = await measuringNow;
        if (await readingSpot is not { } spot || stress.Underlyings.FirstOrDefault(underlying => underlying.UnderlyingSymbol == underlyingSymbol) is not { } measured)
        {
            return null;
        }

        var multiplier = contractMultipliers.Of(underlyingSymbol);
        var candidates = (await Task.WhenAll(chains.Where(HoldsOptions).Select(chain => HedgingOptionsOfAsync(chain, spot.Price, multiplier)))).SelectMany(chain => chain).ToDictionary(candidate => candidate.Option.OptionId);
        var hedging = new StressHedging(Grid, measured.ProfitAndLoss, spot.Price);
        return new StressHedgesView(
            underlyingSymbol,
            stress.MeasuredAt,
            hedging.None.WorstLoss,
            LineOf(hedging.WithTheDeltaOnly(chains.Sum(chain => chain.Greeks.DollarDelta))),
            LineOf(hedging.WithTheUnderlyingOnly()),
            [.. hedging.Ranked(candidates.Values.Select(candidate => candidate.Option), options.Value.StressHedgesProposed).Select(LineOf)]);

        StressHedgeLine LineOf(StressHedge hedge) =>
            new(hedge.Option is { } option ? candidates[option.OptionId].Line : null, hedge.OptionUnits / multiplier, hedge.UnderlyingUnits, hedge.WorstLoss, hedge.Cost);
    }

    private static bool HoldsOptions(StressedChain chain) => chain.Units is { } units && units.Any(unit => !unit.IsTheUnderlying);

    private Task<IReadOnlyList<(HedgingOption Option, HedgingOptionLine Line)>> HedgingOptionsOfAsync(StressedChain chain, double spot, decimal multiplier)
    {
        var expiryDate = chain.Greeks.ExpiryDate;
        var unitsHeld = (chain.Units ?? []).ToDictionary(unit => unit.InstrumentId, unit => unit.Units);
        return WhileValuedAsync<(HedgingOption Option, HedgingOptionLine Line)>(chain, [], async (update, optionChain) =>
        {
            if (update.IsExpired)
            {
                return [];
            }

            var lines = Enumerable.Range(0, update.Values.OptionCount).Select(update.Values.LineAt).ToDictionary(line => line.OptionId);
            var quoted = OptionOnTheScreen
                .ClosestTo(spot, lines.Values.Select(line => new OptionOnTheScreen(line.OptionId, line.Strike, line.BidPrice, line.AskPrice, line.BidAmount, line.AskAmount)), options.Value.StressHedgeOptionsPerChain)
                .ToDictionary(option => option.OptionId);
            return
            [
                .. from stressed in await optionChain.ValueUnderStressAsync([.. quoted.Keys], QuoteStreamMapping.StressMoves)
                   let line = lines[stressed.OptionId]
                   let option = HedgingOption.Of(quoted[stressed.OptionId], expiryDate, stressed.TheoreticalValue, stressed.ValuesAfterEachMove, multiplier, unitsHeld.GetValueOrDefault(stressed.OptionId))
                   where option is not null
                   select (option, new HedgingOptionLine(line.OptionId, expiryDate, (decimal)line.Strike, line.Right.ToString())),
            ];
        });
    }

    private async Task<DeskStressView> MeasureNowAsync()
    {
        var held = await GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk).DescribeHoldingsAsync();
        StressedChain[] chains = [.. held.Select(QuoteStreamMapping.ToStressedChain)];
        var values = await Task.WhenAll(chains.Select(chain => ValuesAfterAsync(chain, QuoteStreamMapping.StressMoves)));
        var spots = await SpotsOfAsync(chains);
        var stressedOptions = values.SelectMany(chain => chain).ToDictionary(option => option.OptionId, option => new OptionUnderStress(option.TheoreticalValue, option.ValuesAfterEachMove));
        var stress = DeskStress.Of(Grid, chains, stressedOptions, spots);
        latest = new DeskStressView(
            timeProvider.GetUtcNow(),
            [.. Grid.SpotMovesInPercent],
            [.. Grid.VolatilityMovesInPoints],
            [.. stress.Underlyings.Select(underlying => new UnderlyingStressView(underlying.UnderlyingSymbol, [.. underlying.ProfitAndLoss], [.. underlying.EstimatedExpiries], DeskStress.WorstMoveOf(underlying.ProfitAndLoss)))],
            [.. stress.DeskProfitAndLoss],
            DeskStress.WorstMoveOf(stress.DeskProfitAndLoss),
            [.. ShocksOf(chains, stressedOptions, spots)]);
        return latest;
    }

    private async Task<ValueAtRiskView> MeasureValueAtRiskNowAsync()
    {
        var held = await GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk).DescribeHoldingsAsync();
        var chainsByUnderlying = held.Select(QuoteStreamMapping.ToStressedChain).ToLookup(chain => chain.Greeks.UnderlyingSymbol, StringComparer.Ordinal);
        string[] underlyings = [.. chainsByUnderlying.Select(underlying => underlying.Key).Order(StringComparer.Ordinal)];
        var histories = (await Task.WhenAll(underlyings.Select(async underlyingSymbol => (Symbol: underlyingSymbol, Moves: await DailyMovesOfAsync(underlyingSymbol))))).ToLookup(history => history.Moves.Count >= ValueAtRisk.FewestDays);
        var covered = histories[true].ToArray();
        var days = MarketHistoryMoves.DaysKnownForAll(covered.Select(history => history.Moves));
        var movesByCovered = covered.ToDictionary(history => history.Symbol, history => MovesOn(days, history.Moves), StringComparer.Ordinal);
        string[] livedCrises = [.. underlyings.Where(underlyingSymbol => PastCrises.MovesOf(underlyingSymbol).Count > 0)];
        var revalued = await Task.WhenAll(movesByCovered.Keys.Union(livedCrises).Select(underlyingSymbol =>
            ProfitAndLossOverAsync(underlyingSymbol, [.. chainsByUnderlying[underlyingSymbol]], [.. PastCrises.MovesOf(underlyingSymbol), .. movesByCovered.GetValueOrDefault(underlyingSymbol) ?? []])));
        var profitAndLossByUnderlying = revalued.ToDictionary(underlying => underlying.UnderlyingSymbol, underlying => underlying.ProfitAndLoss, StringComparer.Ordinal);
        var measured = ValueAtRisk.Of(days, [.. movesByCovered.Keys.Select(underlyingSymbol => (IReadOnlyList<decimal>)[.. profitAndLossByUnderlying[underlyingSymbol].Skip(PastCrises.MovesOf(underlyingSymbol).Count)])]);
        var crises = PastCrises.ReplayedOn([.. livedCrises.Select(underlyingSymbol => profitAndLossByUnderlying[underlyingSymbol])]);
        latestValueAtRisk = new ValueAtRiskView(
            timeProvider.GetUtcNow(),
            measured is null ? null : QuoteStreamMapping.ToLosses(measured, days),
            [.. covered.Select(history => history.Symbol)],
            [.. histories[false].Select(history => history.Symbol)],
            [.. revalued.Where(underlying => underlying.EstimatedExpiries.Count > 0).Select(underlying => underlying.UnderlyingSymbol)],
            crises.Count == 0 ? null : QuoteStreamMapping.ToReplayedCrises(livedCrises, crises));
        return latestValueAtRisk;
    }

    private async Task<StressedUnderlying> ProfitAndLossOverAsync(string underlyingSymbol, StressedChain[] chains, IReadOnlyList<MarketMove> moves)
    {
        var spots = await SpotsOfAsync(chains);
        MarketMoveLine[] lines = [.. moves.Select(move => new MarketMoveLine(move.SpotMoveInPercent, move.VolatilityMoveInPoints))];
        var values = await Task.WhenAll(chains.Select(chain => ValuesAfterAsync(chain, lines)));
        var revaluedOptions = values.SelectMany(chain => chain).ToDictionary(option => option.OptionId, option => new OptionUnderStress(option.TheoreticalValue, option.ValuesAfterEachMove));
        return DeskStress.ProfitAndLossOf(underlyingSymbol, chains, moves, (symbol, held) => DeskStress.ChangesOf(held, symbol, moves, revaluedOptions, spots));
    }

    private static IReadOnlyList<MarketMove> MovesOn(IReadOnlyList<DateOnly> days, IReadOnlyList<MarketDayMove> moves)
    {
        var moveByDay = moves.ToDictionary(move => move.Day, move => move.Move);
        return [.. days.Select(day => moveByDay[day])];
    }

    private async Task<IReadOnlyList<MarketDayMove>> DailyMovesOfAsync(string underlyingSymbol)
    {
        var now = timeProvider.GetUtcNow();
        if (movesByUnderlying.TryGetValue(underlyingSymbol, out var known) && now - known.ReadAt < options.Value.MarketDaysRefreshInterval)
        {
            return known.Moves;
        }

        var moves = MarketHistoryMoves.DayByDay(await marketDays.FinishedDaysOfAsync(underlyingSymbol));
        if (moves.Count == 0)
        {
            return known.Moves ?? [];
        }

        movesByUnderlying[underlyingSymbol] = (now, moves);
        return moves;
    }

    private static IEnumerable<UnitShockLine> ShocksOf(StressedChain[] chains, Dictionary<Guid, OptionUnderStress> stressedOptions, Dictionary<string, double> spots)
    {
        var moves = Grid.Moves;
        foreach (var chain in chains)
        {
            foreach (var held in chain.Units ?? [])
            {
                if (DeskStress.ChangesOf(held, chain.Greeks.UnderlyingSymbol, moves, stressedOptions, spots) is { } changes)
                {
                    yield return new UnitShockLine(chain.Greeks.UnderlyingSymbol, held.InstrumentId, [.. changes]);
                }
            }
        }
    }

    private async Task<Dictionary<string, double>> SpotsOfAsync(StressedChain[] chains)
    {
        var spots = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var underlyingSymbol in chains.Where(chain => chain.Units is { } units && units.Any(unit => unit.IsTheUnderlying)).Select(chain => chain.Greeks.UnderlyingSymbol).Distinct(StringComparer.Ordinal))
        {
            if (await GrainFactory.GetGrain<IUnderlyingGrain>(underlyingSymbol).DescribeCompositeSpotAsync() is { } spot)
            {
                spots[underlyingSymbol] = spot.Price;
            }
        }

        return spots;
    }

    private async Task<IReadOnlyList<StressedTheoreticalValue>> ValuesAfterAsync(StressedChain chain, MarketMoveLine[] moves)
    {
        Guid[] optionIds = [.. (chain.Units ?? []).Where(unit => !unit.IsTheUnderlying).Select(unit => unit.InstrumentId)];
        if (optionIds.Length == 0)
        {
            return [];
        }

        return await WhileValuedAsync<StressedTheoreticalValue>(chain, optionIds, async (_, optionChain) =>
        {
            var values = new List<StressedTheoreticalValue>(optionIds.Length);
            foreach (var valuedTogether in optionIds.Chunk(OptionsValuedInOneCall))
            {
                values.AddRange(await optionChain.ValueUnderStressAsync(valuedTogether, moves));
            }

            return values;
        });
    }

    private async Task<IReadOnlyList<T>> WhileValuedAsync<T>(StressedChain chain, Guid[] optionIds, Func<OptionChainTheoreticalValuesUpdate, IOptionChainGrain, Task<IReadOnlyList<T>>> read)
    {
        var optionChain = GrainFactory.GetGrain<IOptionChainGrain>(OptionChainGrainKey.For(chain.Greeks.UnderlyingSymbol, chain.Greeks.ExpiryDate));
        var openedAt = timeProvider.GetTimestamp();
        using var reading = new CancellationTokenSource(options.Value.StressReadTimeout, timeProvider);
        var updates = optionIds.Length == 0 ? optionChain.WatchTheoreticalValuesAsync(reading.Token) : optionChain.WatchOptionsAsync(optionIds, reading.Token);
        try
        {
            await foreach (var update in updates)
            {
                if (update.VolatilitySource != PackageMarket.VolatilityFromTheCalibration || timeProvider.GetElapsedTime(openedAt) >= options.Value.StressSmileWait)
                {
                    return await read(update, optionChain);
                }
            }
        }
        catch (Exception exception) when (exception is not OperationCanceledException || reading.IsCancellationRequested)
        {
            LogChainNotRevalued(exception, chain.Greeks.UnderlyingSymbol, chain.Greeks.ExpiryDate);
        }

        return [];
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "The chain {Underlying} {Expiry} could not be revalued under stress; its loss is estimated from its greeks")]
    private partial void LogChainNotRevalued(Exception exception, string underlying, DateOnly expiry);
}
