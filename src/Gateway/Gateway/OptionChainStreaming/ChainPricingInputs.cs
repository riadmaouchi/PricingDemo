using Pricing.Contracts;

namespace Gateway.OptionChainStreaming;

public interface IChainPricingInputs
{
    Task<PricingInputsReading?> DescribeAsync(string underlyingSymbol, DateOnly expiryDate);
}

public sealed class OrleansChainPricingInputs(IClusterClient clusterClient) : IChainPricingInputs
{
    public Task<PricingInputsReading?> DescribeAsync(string underlyingSymbol, DateOnly expiryDate) =>
        clusterClient.GetGrain<IOptionChainGrain>(OptionChainGrainKey.For(underlyingSymbol.Trim().ToUpperInvariant(), expiryDate)).DescribePricingInputsAsync();
}

public sealed record PricingInputsMessage(
    long ParametersVersion,
    double ParametersVolatility,
    double ParametersRiskFreeRate,
    double ParametersDividendYield,
    bool ForcesVolatility,
    bool ForcesCarry,
    double SpotPrice,
    double YearsToExpiry,
    double Forward,
    string VolatilitySource,
    int SmileStrikes,
    double AtTheMoneyVolatility,
    string CarrySource,
    int PairedStrikes,
    double RiskFreeRate,
    double DividendYield,
    double DiscountFactor,
    int FuturesVenues = 0)
{
    public static PricingInputsMessage Of(PricingInputsReading reading) =>
        new(
            reading.ParametersVersion,
            reading.ParametersVolatility,
            reading.ParametersRiskFreeRate,
            reading.ParametersDividendYield,
            reading.ForcesVolatility,
            reading.ForcesCarry,
            reading.SpotPrice,
            reading.YearsToExpiry,
            Finite(reading.Forward),
            reading.VolatilitySource,
            reading.SmileStrikes,
            Finite(reading.AtTheMoneyVolatility),
            reading.CarrySource,
            reading.PairedStrikes,
            Finite(reading.RiskFreeRate),
            Finite(reading.DividendYield),
            Finite(reading.DiscountFactor),
            reading.FuturesVenues);

    private static double Finite(double value) => double.IsFinite(value) ? value : 0;
}
