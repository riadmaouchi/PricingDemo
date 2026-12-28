namespace Quoting.Contracts;

[GenerateSerializer]
[Immutable]
[Alias("Quoting.DayOfLossLine")]
public sealed record DayOfLossLine(
    [property: Id(0)] DateOnly Day,
    [property: Id(1)] decimal ProfitAndLoss);

[GenerateSerializer]
[Immutable]
[Alias("Quoting.HistoricalLosses")]
public sealed record HistoricalLosses(
    [property: Id(0)] int Days,
    [property: Id(1)] DateOnly FirstDay,
    [property: Id(2)] DateOnly LastDay,
    [property: Id(3)] decimal At95Percent,
    [property: Id(4)] decimal At99Percent,
    [property: Id(5)] decimal ExpectedShortfall,
    [property: Id(6)] DayOfLossLine[] WorstDays);

[GenerateSerializer]
[Immutable]
[Alias("Quoting.ValueAtRiskView")]
public sealed record ValueAtRiskView(
    [property: Id(0)] DateTimeOffset MeasuredAt,
    [property: Id(1)] HistoricalLosses? Losses,
    [property: Id(2)] string[] CoveredUnderlyings,
    [property: Id(3)] string[] UnderlyingsWithoutHistory,
    [property: Id(4)] string[] EstimatedUnderlyings,
    [property: Id(5)] ReplayedCrises? Crises = null);

[GenerateSerializer]
[Immutable]
[Alias("Quoting.ReplayedCrises")]
public sealed record ReplayedCrises(
    [property: Id(0)] string[] Underlyings,
    [property: Id(1)] CrisisLine[] Lines);

[GenerateSerializer]
[Immutable]
[Alias("Quoting.CrisisLine")]
public sealed record CrisisLine(
    [property: Id(0)] string Name,
    [property: Id(1)] DateOnly FirstDay,
    [property: Id(2)] DateOnly LastDay,
    [property: Id(3)] decimal ProfitAndLoss);
