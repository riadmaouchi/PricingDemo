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
    [property: Id(5)] IReadOnlyList<HedgeVenueShare>? Shares = null);

[Alias("Quoting.IHedgeRouteGrain")]
public interface IHedgeRouteGrain : IGrainWithGuidKey
{
    [Alias("Execute")]
    Task<HedgeRouteOutcome> ExecuteAsync(HedgeRouteTerms terms);

    [Alias("Forget")]
    Task ForgetAsync();
}
