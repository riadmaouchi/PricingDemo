namespace Quoting.Contracts;

[GenerateSerializer]
[Immutable]
[Alias("Quoting.BookRiskLine")]
public sealed record BookRiskLine(
    [property: Id(0)] decimal WorstLoss,
    [property: Id(1)] decimal ResultOfAMoveOnceHedged);

[GenerateSerializer]
[Immutable]
[Alias("Quoting.RiskAfterTrade")]
public sealed record RiskAfterTrade(
    [property: Id(0)] BookRiskLine Before,
    [property: Id(1)] BookRiskLine After,
    [property: Id(2)] bool IsEstimated,
    [property: Id(3)] string? Refusal);

[GenerateSerializer]
[Immutable]
[Alias("Quoting.TradeRiskView")]
public sealed record TradeRiskView(
    [property: Id(0)] RiskAfterTrade IfClientBuys,
    [property: Id(1)] RiskAfterTrade IfClientSells);
