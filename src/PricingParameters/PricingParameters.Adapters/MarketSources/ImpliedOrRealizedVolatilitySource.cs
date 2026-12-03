using PricingParameters.UseCases;

namespace PricingParameters.Adapters.MarketSources;

public sealed class ImpliedOrRealizedVolatilitySource(DeribitVolatilityIndexSource impliedVolatilityIndex, BinanceRealizedVolatilitySource realizedVolatility) : IImpliedVolatilityIndexSource
{
    private static readonly HashSet<string> UnderlyingsWithDeribitVolatilityIndex = new(["BTC", "ETH"], StringComparer.Ordinal);

    public async Task<double?> FindCurrentImpliedVolatilityAsync(string underlyingSymbol, CancellationToken cancellationToken) =>
        UnderlyingsWithDeribitVolatilityIndex.Contains(underlyingSymbol)
            ? await impliedVolatilityIndex.FindCurrentImpliedVolatilityAsync(underlyingSymbol, cancellationToken)
            : await realizedVolatility.FindThirtyDayRealizedVolatilityAsync(underlyingSymbol, cancellationToken);
}
