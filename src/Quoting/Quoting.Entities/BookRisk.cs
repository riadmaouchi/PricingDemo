namespace Quoting.Entities;

public sealed record BookRisk(decimal WorstLoss, decimal ResultOfAMoveOnceHedged, bool IsEstimated)
{
    public static BookRisk Of(DeskStress stress, string underlyingSymbol)
    {
        var moved = stress.Underlyings.FirstOrDefault(underlying => underlying.UnderlyingSymbol == underlyingSymbol);
        return new BookRisk(
            StressLossLimit.WorstLossOf(stress.SumProfitAndLoss()),
            moved is null ? 0m : ResultOnceHedgedOf(stress.Grid, moved.ProfitAndLoss),
            stress.Underlyings.Any(underlying => underlying.EstimatedExpiries.Count > 0));
    }

    private static decimal ResultOnceHedgedOf(StressGrid grid, IReadOnlyList<decimal> profitAndLoss) =>
        (profitAndLoss[grid.IndexOf(-NearExpiryWatch.SpotMoveInPercent)] + profitAndLoss[grid.IndexOf(NearExpiryWatch.SpotMoveInPercent)]) / 2;
}
