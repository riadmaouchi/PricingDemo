namespace Quoting.Entities;

public sealed record HedgingOption(Guid OptionId, DateOnly ExpiryDate, IReadOnlyList<double> ChangesPerUnit, double CostPerUnit, decimal UnitStep, decimal MostUnitsBought, decimal UnitsHeld = 0m);

public sealed record StressHedge(HedgingOption? Option, decimal OptionUnits, decimal UnderlyingUnits, decimal WorstLoss, decimal Cost)
{
    public decimal WorstLossAndCost => WorstLoss + Cost;
}

public sealed class StressHedging(StressGrid grid, IReadOnlyList<decimal> profitAndLoss, double spot)
{
    private const int Narrowings = 60;
    private const int UnderlyingDecimals = 8;

    private readonly double[] held = [.. profitAndLoss.Select(amount => (double)amount)];
    private readonly double[] underlyingChanges = [.. grid.Moves.Select(move => spot * move.SpotMoveInPercent / 100)];

    public StressHedge None => new(null, 0m, 0m, WorstLossAfter(null, 0m, 0m), 0m);

    public StressHedge WithTheDeltaOnly(decimal dollarDelta) => Sized(null, 0m, -(double)dollarDelta / spot);

    public StressHedge WithTheUnderlyingOnly() => Best(null, 0m);

    public StressHedge With(HedgingOption option)
    {
        var least = -(double)Math.Max(0m, option.UnitsHeld);
        var most = (double)option.MostUnitsBought;
        for (var narrowing = 0; narrowing < Narrowings; narrowing++)
        {
            var third = (most - least) / 3;
            if (LossAndCostOf(option, least + third) <= LossAndCostOf(option, most - third))
            {
                most -= third;
            }
            else
            {
                least += third;
            }
        }

        var steps = Math.Floor((decimal)((least + most) / 2) / option.UnitStep);
        return new[] { steps * option.UnitStep, (steps + 1) * option.UnitStep }
            .Select(units => Math.Clamp(units, -Math.Max(0m, option.UnitsHeld), option.MostUnitsBought))
            .Append(0m)
            .Select(units => Best(option, units))
            .MinBy(hedge => hedge.WorstLossAndCost)!;
    }

    public IReadOnlyList<StressHedge> Ranked(IEnumerable<HedgingOption> options, int most) =>
        [
            .. options
                .Select(With)
                .Where(hedge => hedge.OptionUnits != 0m)
                .OrderBy(hedge => hedge.WorstLossAndCost)
                .Take(most),
        ];

    private double LossAndCostOf(HedgingOption option, double units) =>
        SmallestLossWith(option, units).Loss + (Math.Abs(units) * option.CostPerUnit);

    private StressHedge Best(HedgingOption? option, decimal optionUnits) =>
        Sized(option, optionUnits, SmallestLossWith(option, (double)optionUnits).UnderlyingUnits);

    private StressHedge Sized(HedgingOption? option, decimal optionUnits, double underlyingUnits)
    {
        var underlying = decimal.Round((decimal)underlyingUnits, UnderlyingDecimals);
        var cost = decimal.Round(Math.Abs(optionUnits) * (decimal)(option?.CostPerUnit ?? 0), 2);
        return new StressHedge(optionUnits == 0m ? null : option, optionUnits, underlying, WorstLossAfter(option, optionUnits, underlying), cost);
    }

    private decimal WorstLossAfter(HedgingOption? option, decimal optionUnits, decimal underlyingUnits) =>
        StressLossLimit.WorstLossOf(
        [
            .. held.Select((amount, move) => decimal.Round((decimal)(amount + ((double)optionUnits * ChangeOf(option, move)) + ((double)underlyingUnits * underlyingChanges[move])), 2)),
        ]);

    private static double ChangeOf(HedgingOption? option, int move) => option?.ChangesPerUnit[move] ?? 0;

    private (double Loss, double UnderlyingUnits) SmallestLossWith(HedgingOption? option, double optionUnits)
    {
        var losses = held
            .Select((amount, move) => (Loss: -(amount + (optionUnits * ChangeOf(option, move))), Slope: -underlyingChanges[move]))
            .GroupBy(move => move.Slope)
            .Select(moves => (Slope: moves.Key, Loss: moves.Max(move => move.Loss)))
            .ToArray();
        var loss = Math.Max(0, losses.Where(line => line.Slope == 0).Select(line => line.Loss).DefaultIfEmpty(0).Max());
        foreach (var falling in losses.Where(line => line.Slope < 0))
        {
            foreach (var rising in losses.Where(line => line.Slope > 0))
            {
                loss = Math.Max(loss, ((rising.Slope * falling.Loss) - (falling.Slope * rising.Loss)) / (rising.Slope - falling.Slope));
            }
        }

        var least = losses.Where(line => line.Slope < 0).Select(line => (loss - line.Loss) / line.Slope).DefaultIfEmpty(0).Max();
        var most = losses.Where(line => line.Slope > 0).Select(line => (loss - line.Loss) / line.Slope).DefaultIfEmpty(0).Min();
        return (loss, least <= 0 && most >= 0 ? 0 : least > 0 ? least : most);
    }
}
