namespace TokenLedger.Entities;

public sealed record MarginedOption(OptionHolding Holding, decimal UnitsPerContract, StressedOption? Stressed)
{
    public double Units => (double)(Holding.Quantity * UnitsPerContract);

    public bool IsMeasured => Stressed is { IsMeasured: true };
}

public sealed record ClientMargin(string AccountId, decimal Pledged, decimal Haircut, decimal? Required)
{
    public decimal CollateralValue => Pledged * (1m - Haircut);

    public decimal? PledgeToKeep => Required is { } required ? RoundedUp(required / (1m - Haircut)) : null;

    public decimal? TokensMissing => PledgeToKeep is { } needed ? Math.Max(needed - Pledged, 0m) : null;

    public bool IsMeasured => Required is not null;

    public static decimal? RequiredFor(IReadOnlyCollection<MarginedOption> options)
    {
        if (options.Any(option => option.Holding.Quantity < 0m && !option.IsMeasured))
        {
            return null;
        }

        var worst = options.Where(option => option.IsMeasured)
            .GroupBy(option => option.Holding.Option.UnderlyingSymbol, StringComparer.Ordinal)
            .Sum(WorstDebtOf);
        return decimal.Round((decimal)worst, TokenMovement.Decimals);
    }

    private static double WorstDebtOf(IEnumerable<MarginedOption> options)
    {
        MarginedOption[] held = [.. options];
        var worstValue = Enumerable.Range(0, MarginMoves.All.Count).Min(move => held.Sum(option => option.Units * option.Stressed!.ValuesAfterEachMove[move]));
        return Math.Max(-worstValue, 0d);
    }

    private static decimal RoundedUp(decimal amount) => decimal.Round(amount, TokenMovement.Decimals, MidpointRounding.ToPositiveInfinity);
}
