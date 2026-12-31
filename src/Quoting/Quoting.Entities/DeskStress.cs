namespace Quoting.Entities;

public readonly record struct MarketMove(double SpotMoveInPercent, double VolatilityMoveInPoints);

public sealed record StressGrid(IReadOnlyList<double> SpotMovesInPercent, IReadOnlyList<double> VolatilityMovesInPoints)
{
    public static readonly StressGrid Default = new([-30, -20, -10, -5, 0, 5, 10, 20, 30], [-10, 0, 10, 25]);

    public IReadOnlyList<MarketMove> ListMoves() =>
        [.. VolatilityMovesInPoints.SelectMany(volatilityMove => SpotMovesInPercent.Select(spotMove => new MarketMove(spotMove, volatilityMove)))];

    public int IndexOf(double spotMoveInPercent) => ListMoves().ToList().IndexOf(new MarketMove(spotMoveInPercent, 0));
}

public sealed record OptionUnderStress(double Value, IReadOnlyList<double> ValuesAfterEachMove);

public delegate IReadOnlyList<double>? ChangesPerUnit(string underlyingSymbol, HeldUnits held);

public sealed record StressedChain(ChainGreeks Greeks, IReadOnlyList<HeldUnits>? Units);

public sealed record StressedUnderlying(string UnderlyingSymbol, IReadOnlyList<decimal> ProfitAndLoss, IReadOnlyList<DateOnly> EstimatedExpiries);

public sealed record DeskStress(StressGrid Grid, IReadOnlyList<StressedUnderlying> Underlyings)
{
    public IReadOnlyList<decimal> SumProfitAndLoss() =>
        [.. Enumerable.Range(0, Grid.ListMoves().Count).Select(move => Underlyings.Sum(underlying => underlying.ProfitAndLoss[move]))];

    public static int? WorstMoveOf(IReadOnlyList<decimal> profitAndLoss)
    {
        int? worst = null;
        for (var move = 0; move < profitAndLoss.Count; move++)
        {
            if (profitAndLoss[move] < (worst is { } known ? profitAndLoss[known] : 0m))
            {
                worst = move;
            }
        }

        return worst;
    }

    public static DeskStress Of(
        StressGrid grid,
        IReadOnlyList<StressedChain> chains,
        IReadOnlyDictionary<Guid, OptionUnderStress> options,
        IReadOnlyDictionary<string, double> spots)
    {
        var moves = grid.ListMoves();
        return Of(grid, chains, (underlyingSymbol, held) => ChangesOf(held, underlyingSymbol, moves, options, spots));
    }

    public static DeskStress Of(StressGrid grid, IReadOnlyList<StressedChain> chains, ChangesPerUnit changesOf)
    {
        var moves = grid.ListMoves();
        return new DeskStress(
            grid,
            [
                .. chains
                    .GroupBy(chain => chain.Greeks.UnderlyingSymbol, StringComparer.Ordinal)
                    .OrderBy(underlying => underlying.Key, StringComparer.Ordinal)
                    .Select(underlying => ProfitAndLossOf(underlying.Key, [.. underlying], moves, changesOf)),
            ]);
    }

    public static StressedUnderlying ProfitAndLossOf(string underlyingSymbol, IReadOnlyList<StressedChain> chains, IReadOnlyList<MarketMove> moves, ChangesPerUnit changesOf)
    {
        (StressedChain Chain, decimal[]? Revalued)[] revaluedChains = [.. chains.Select(chain => (chain, RevaluedOf(chain, moves, changesOf)))];
        var profitAndLoss = new decimal[moves.Count];
        foreach (var (chain, revalued) in revaluedChains)
        {
            for (var move = 0; move < moves.Count; move++)
            {
                profitAndLoss[move] += revalued is null ? EstimateOf(chain.Greeks, moves[move]) : revalued[move];
            }
        }

        return new StressedUnderlying(
            underlyingSymbol,
            [.. profitAndLoss.Select(amount => decimal.Round(amount, 2))],
            [.. revaluedChains.Where(chain => chain.Revalued is null).Select(chain => chain.Chain.Greeks.ExpiryDate).Order()]);
    }

    private static decimal EstimateOf(ChainGreeks greeks, MarketMove move) =>
        (greeks.DollarDelta * (decimal)move.SpotMoveInPercent / 100) + (greeks.VegaPerVolatilityPoint * (decimal)move.VolatilityMoveInPoints);

    private static decimal[]? RevaluedOf(StressedChain chain, IReadOnlyList<MarketMove> moves, ChangesPerUnit changesOf)
    {
        if (chain.Units is not { } units)
        {
            return null;
        }

        var profitAndLoss = new decimal[moves.Count];
        foreach (var held in units)
        {
            if (changesOf(chain.Greeks.UnderlyingSymbol, held) is not { } changes || changes.Count != moves.Count || !changes.All(double.IsFinite))
            {
                return null;
            }

            for (var move = 0; move < moves.Count; move++)
            {
                profitAndLoss[move] += held.Units * (decimal)changes[move];
            }
        }

        return profitAndLoss;
    }

    public static IReadOnlyList<double>? ChangesOf(
        HeldUnits held,
        string underlyingSymbol,
        IReadOnlyList<MarketMove> moves,
        IReadOnlyDictionary<Guid, OptionUnderStress> options,
        IReadOnlyDictionary<string, double> spots)
    {
        double[]? changes = null;
        if (held.IsTheUnderlying)
        {
            changes = spots.TryGetValue(underlyingSymbol, out var spot) ? [.. moves.Select(move => spot * move.SpotMoveInPercent / 100)] : null;
        }
        else if (options.TryGetValue(held.InstrumentId, out var option) && option.ValuesAfterEachMove.Count == moves.Count)
        {
            changes = [.. option.ValuesAfterEachMove.Select(value => value - option.Value)];
        }

        return changes;
    }
}
