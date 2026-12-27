namespace Quoting.Entities;

public sealed record StressLossLimit(decimal MaximumLoss)
{
    public static readonly StressLossLimit Default = new(5_000_000m);

    public static decimal WorstLossOf(IReadOnlyList<decimal> profitAndLoss) =>
        DeskStress.WorstMoveOf(profitAndLoss) is { } worst ? -profitAndLoss[worst] : 0m;

    public RiskRefusal? RefusalOf(IReadOnlyList<decimal> held, IReadOnlyList<decimal> traded)
    {
        var worstAfter = WorstLossOf([.. held.Zip(traded, (before, change) => before + change)]);
        return worstAfter > ReachableLoss(held) ? RiskRefusal.StressLossTooLarge : null;
    }

    public decimal AcceptableShareOf(IReadOnlyList<decimal> held, IReadOnlyList<decimal> traded)
    {
        var reachable = ReachableLoss(held);
        return held
            .Zip(traded, (before, change) => change < 0 ? (before + reachable) / -change : 1m)
            .Aggregate(1m, Math.Min);
    }

    private decimal ReachableLoss(IReadOnlyList<decimal> held) => Math.Max(MaximumLoss, WorstLossOf(held));
}
