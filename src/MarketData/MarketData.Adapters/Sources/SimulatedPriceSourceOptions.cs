using MarketData.Entities;

namespace MarketData.Adapters.Sources;

public sealed class SimulatedPriceSourceOptions
{
    public static readonly SimulatedUnderlying[] DefaultUnderlyings =
    [
        new() { Symbol = "BTC", InitialPrice = 60_000, AnnualVolatility = 0.55 },
        new() { Symbol = "ETH", InitialPrice = 3_000, AnnualVolatility = 0.7 },
        new() { Symbol = "SPX", InitialPrice = 6_800, AnnualVolatility = 0.16 },
    ];

    public TimeSpan QuoteInterval { get; set; } = TimeSpan.FromMilliseconds(50);

    public int RandomSeed { get; set; } = 42;

    public SimulatedUnderlying[] Underlyings { get; set; } = [];

    public IReadOnlyList<SimulatedUnderlying> EffectiveUnderlyings => Underlyings.Length > 0 ? Underlyings : DefaultUnderlyings;

    public SimulatedSpotPath SpotPathOf(SimulatedUnderlying underlying) =>
        new(underlying.InitialPrice, underlying.AnnualVolatility, SimulatedSpotPath.SeedOf(RandomSeed, underlying.Symbol), QuoteInterval);
}
