namespace Quoting.Contracts;

[Alias("Quoting.IDeskStressGrain")]
public interface IDeskStressGrain : IGrainWithStringKey
{
    const string Desk = "desk";

    [Alias("Measure")]
    Task<DeskStressView> MeasureAsync();
}

[GenerateSerializer]
[Immutable]
[Alias("Quoting.DeskHeldUnits")]
public sealed record DeskHeldUnits(
    [property: Id(0)] Guid InstrumentId,
    [property: Id(1)] decimal Units,
    [property: Id(2)] double[]? ChangesAfterEachMove = null);

[GenerateSerializer]
[Immutable]
[Alias("Quoting.UnderlyingStressView")]
public sealed record UnderlyingStressView(
    [property: Id(0)] string UnderlyingSymbol,
    [property: Id(1)] decimal[] ProfitAndLoss,
    [property: Id(2)] DateOnly[] EstimatedExpiries,
    [property: Id(3)] int? WorstMove);

[GenerateSerializer]
[Immutable]
[Alias("Quoting.DeskStressView")]
public sealed record DeskStressView(
    [property: Id(0)] DateTimeOffset MeasuredAt,
    [property: Id(1)] double[] SpotMovesInPercent,
    [property: Id(2)] double[] VolatilityMovesInPoints,
    [property: Id(3)] UnderlyingStressView[] Underlyings,
    [property: Id(4)] decimal[] DeskProfitAndLoss,
    [property: Id(5)] int? WorstMove,
    [property: Id(6)] UnitShockLine[]? Shocks = null);

[GenerateSerializer]
[Immutable]
[Alias("Quoting.UnitShockLine")]
public sealed record UnitShockLine(
    [property: Id(0)] string UnderlyingSymbol,
    [property: Id(1)] Guid InstrumentId,
    [property: Id(2)] double[] ChangesAfterEachMove);
