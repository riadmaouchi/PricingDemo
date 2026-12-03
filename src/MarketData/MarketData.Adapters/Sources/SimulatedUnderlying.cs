namespace MarketData.Adapters.Sources;

public sealed class SimulatedUnderlying
{
    public string Symbol { get; set; } = string.Empty;

    public double InitialPrice { get; set; }

    public double AnnualVolatility { get; set; } = 0.5;

    public double AnnualDrift { get; set; }
}
