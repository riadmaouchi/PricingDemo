namespace Quoting.Contracts;

[GenerateSerializer]
[Immutable]
[Alias("Quoting.HedgeRouteTerms")]
public sealed record HedgeRouteTerms(
    [property: Id(0)] string UnderlyingSymbol,
    [property: Id(1)] string Side,
    [property: Id(2)] decimal Units,
    [property: Id(3)] decimal? LimitPrice);

[GenerateSerializer]
[Immutable]
[Alias("Quoting.HedgeRouteOutcome")]
public sealed record HedgeRouteOutcome(
    [property: Id(0)] decimal Units,
    [property: Id(1)] decimal Price,
    [property: Id(2)] decimal Fees,
    [property: Id(3)] DateTimeOffset ExecutedAt,
    [property: Id(4)] bool IsAwaited,
    [property: Id(5)] IReadOnlyList<HedgeVenueShare>? Shares = null,
    [property: Id(6)] HedgeRoutingLine? Routing = null);

[GenerateSerializer]
[Immutable]
[Alias("Quoting.HedgeRoutingLine")]
public sealed record HedgeRoutingLine(
    [property: Id(0)] decimal UnitsAsked,
    [property: Id(1)] HedgeVenueShare? BestVenue,
    [property: Id(2)] decimal? SavedAgainstBestVenue,
    [property: Id(3)] IReadOnlyList<HedgeChildOrderLine> Orders);

[GenerateSerializer]
[Immutable]
[Alias("Quoting.HedgeChildOrderLine")]
public sealed record HedgeChildOrderLine(
    [property: Id(0)] string Venue,
    [property: Id(1)] decimal Units,
    [property: Id(2)] decimal LimitPrice,
    [property: Id(3)] DateTimeOffset SentAt,
    [property: Id(4)] string State,
    [property: Id(5)] decimal Filled,
    [property: Id(6)] decimal Price,
    [property: Id(7)] string? Rejection);

[GenerateSerializer]
[Immutable]
[Alias("Quoting.AwaitedHedgeLine")]
public sealed record AwaitedHedgeLine(
    [property: Id(0)] Guid HedgeId,
    [property: Id(1)] string UnderlyingSymbol,
    [property: Id(2)] string Side,
    [property: Id(3)] decimal Units);

[Alias("Quoting.IHedgeRouteGrain")]
public interface IHedgeRouteGrain : IGrainWithGuidKey
{
    [Alias("Execute")]
    Task<HedgeRouteOutcome> ExecuteAsync(HedgeRouteTerms terms);

    [Alias("Forget")]
    Task ForgetAsync();
}

[GenerateSerializer]
[Immutable]
[Alias("Quoting.HedgeCostView")]
public sealed record HedgeCostView(
    [property: Id(0)] decimal? AtOnce,
    [property: Id(1)] decimal? OverTime);

[Alias("Quoting.IHedgeCostGrain")]
public interface IHedgeCostGrain : IGrainWithStringKey
{
    [Alias("Estimate")]
    Task<HedgeCostView> EstimateAsync(string side, decimal units, TimeSpan duration);
}
