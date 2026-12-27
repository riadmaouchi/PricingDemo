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
    ILogger<DeskStressGrain> logger) : Grain, IDeskStressGrain
{
    private static readonly StressGrid Grid = StressGrid.Default;

    private DeskStressView? latest;
    private Task<DeskStressView>? measuring;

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

            var quoted = Enumerable.Range(0, update.Values.OptionCount)
                .Select(update.Values.LineAt)
                .Where(line => line.BidPrice > 0 && line.AskPrice >= line.BidPrice)
                .OrderBy(line => Math.Abs(Math.Log(line.Strike / spot)))
                .Take(options.Value.StressHedgeOptionsPerChain)
                .ToDictionary(line => line.OptionId);
            return
            [
                .. from option in await optionChain.ValueUnderStressAsync([.. quoted.Keys], QuoteStreamMapping.StressMoves)
                   let line = quoted[option.OptionId]
                   let changes = option.ValuesAfterEachMove.Select(value => value - option.TheoreticalValue).ToArray()
                   where Array.TrueForAll(changes, double.IsFinite)
                   select (
                       new HedgingOption(
                           option.OptionId,
                           expiryDate,
                           changes,
                           (line.AskPrice - line.BidPrice) / 2,
                           multiplier,
                           WholeContractsOf(line.AskAmount) * multiplier,
                           Math.Min(WholeContractsOf(line.BidAmount) * multiplier, Math.Max(0m, unitsHeld.GetValueOrDefault(option.OptionId)))),
                       new HedgingOptionLine(option.OptionId, expiryDate, (decimal)line.Strike, line.Right.ToString())),
            ];
        });
    }

    private static decimal WholeContractsOf(double shown) => shown is >= 1 and < 1_000_000 ? Math.Floor((decimal)shown) : 0m;

    private async Task<DeskStressView> MeasureNowAsync()
    {
        var held = await GrainFactory.GetGrain<IQuoteBlotterGrain>(IQuoteBlotterGrain.Desk).DescribeHoldingsAsync();
        StressedChain[] chains = [.. held.Select(QuoteStreamMapping.ToStressedChain)];
        var values = await Task.WhenAll(chains.Select(ValuesUnderStressAsync));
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

    private async Task<IReadOnlyList<StressedTheoreticalValue>> ValuesUnderStressAsync(StressedChain chain)
    {
        Guid[] optionIds = [.. (chain.Units ?? []).Where(unit => !unit.IsTheUnderlying).Select(unit => unit.InstrumentId)];
        if (optionIds.Length == 0)
        {
            return [];
        }

        return await WhileValuedAsync(chain, optionIds, (_, optionChain) => optionChain.ValueUnderStressAsync(optionIds, QuoteStreamMapping.StressMoves));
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
                if (update.VolatilitySource != QuoteStream.VolatilityFromTheCalibration || timeProvider.GetElapsedTime(openedAt) >= options.Value.StressSmileWait)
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
