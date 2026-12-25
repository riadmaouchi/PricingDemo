using Microsoft.Extensions.Options;
using PricingParameters.UseCases;

namespace PricingParameters.Adapters.MarketSources;

public sealed class SimulatedMarketSourceOptions
{
    public const string SectionName = "MarketSources:Simulated";

    public static readonly IReadOnlyDictionary<string, double> DefaultVolatilities = new Dictionary<string, double>(StringComparer.Ordinal)
    {
        ["BTC"] = 0.55,
        ["ETH"] = 0.7,
        ["SPX"] = 0.16,
    };

    public bool Enabled { get; set; }

    public double RiskFreeRate { get; set; } = 0.04;

    public Dictionary<string, double> Volatilities { get; set; } = [];

    public IReadOnlyDictionary<string, double> EffectiveVolatilities => Volatilities.Count > 0 ? Volatilities : DefaultVolatilities;
}

public sealed class SimulatedVolatilityIndexSource(IOptions<SimulatedMarketSourceOptions> options) : IImpliedVolatilityIndexSource
{
    public Task<double?> FindCurrentImpliedVolatilityAsync(string underlyingSymbol, CancellationToken cancellationToken) =>
        Task.FromResult<double?>(options.Value.EffectiveVolatilities.TryGetValue(underlyingSymbol, out var volatility) ? volatility : null);
}

public sealed class SimulatedRiskFreeRateSource(IOptions<SimulatedMarketSourceOptions> options) : IRiskFreeRateSource
{
    public Task<double?> FindCurrentRiskFreeRateAsync(CancellationToken cancellationToken) => Task.FromResult<double?>(options.Value.RiskFreeRate);
}
