using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Orleans.Concurrency;
using Pricing.Contracts;
using Quoting.Contracts;
using Quoting.Entities;

namespace Quoting.Grains;

[Reentrant]
public sealed partial class DeskStressGrain(
    [FromKeyedServices(MarketClock.Key)] TimeProvider timeProvider,
    IOptions<QuotingGrainOptions> options,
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

        var optionChain = GrainFactory.GetGrain<IOptionChainGrain>(OptionChainGrainKey.For(chain.Greeks.UnderlyingSymbol, chain.Greeks.ExpiryDate));
        var openedAt = timeProvider.GetTimestamp();
        using var reading = new CancellationTokenSource(options.Value.StressReadTimeout, timeProvider);
        try
        {
            await foreach (var update in optionChain.WatchOptionsAsync(optionIds, reading.Token))
            {
                if (update.VolatilitySource != QuoteStream.VolatilityFromTheCalibration || timeProvider.GetElapsedTime(openedAt) >= options.Value.StressSmileWait)
                {
                    return await optionChain.ValueUnderStressAsync(optionIds, QuoteStreamMapping.StressMoves);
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
