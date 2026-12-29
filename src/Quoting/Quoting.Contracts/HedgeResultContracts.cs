namespace Quoting.Contracts;

[GenerateSerializer]
[Immutable]
[Alias("Quoting.HedgeFlowLine")]
public sealed record HedgeFlowLine(
    [property: Id(0)] string UnderlyingSymbol,
    [property: Id(1)] DateTimeOffset QuarterOfAnHour,
    [property: Id(2)] decimal Units,
    [property: Id(3)] decimal DollarsPaid,
    [property: Id(4)] decimal Fees);

[GenerateSerializer]
[Immutable]
[Alias("Quoting.HedgeResultLine")]
public sealed record HedgeResultLine(
    [property: Id(0)] string UnderlyingSymbol,
    [property: Id(1)] decimal? Result);
