using PricingParameters.UseCases;

namespace PricingParameters.Adapters.MarketSources;

public sealed class ImpliedOrRealizedVolatilitySource(
    DeribitVolatilityIndexSource impliedVolatilityIndex,
    BinanceRealizedVolatilitySource realizedVolatility,
    FredObservations publishedObservations) : IImpliedVolatilityIndexSource
{
    private static readonly HashSet<string> UnderlyingsWithDeribitVolatilityIndex = new(["BTC", "ETH"], StringComparer.Ordinal);
    private static readonly Dictionary<string, string> VolatilityIndexSeriesOfTheIndexes = new(StringComparer.Ordinal) { ["SPX"] = "VIXCLS" };

    public static bool HasADeribitVolatilityIndex(string underlyingSymbol) => UnderlyingsWithDeribitVolatilityIndex.Contains(underlyingSymbol);

    public async Task<double?> FindCurrentImpliedVolatilityAsync(string underlyingSymbol, CancellationToken cancellationToken)
    {
        if (VolatilityIndexSeriesOfTheIndexes.TryGetValue(underlyingSymbol, out var series))
        {
            return await publishedObservations.FindLatestPercentageAsync(series, cancellationToken);
        }

        return HasADeribitVolatilityIndex(underlyingSymbol)
            ? await impliedVolatilityIndex.FindCurrentImpliedVolatilityAsync(underlyingSymbol, cancellationToken)
            : await realizedVolatility.FindThirtyDayRealizedVolatilityAsync(underlyingSymbol, cancellationToken);
    }
}
