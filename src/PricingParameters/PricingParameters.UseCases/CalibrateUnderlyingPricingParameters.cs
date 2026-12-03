using PricingParameters.Entities;

namespace PricingParameters.UseCases;

public sealed class CalibrateUnderlyingPricingParameters(
    IImpliedVolatilityIndexSource volatilitySource,
    IRiskFreeRateSource riskFreeRateSource,
    IUnderlyingPricingParametersRepository repository,
    SetUnderlyingPricingParameters setParameters)
{
    public const double DefaultDividendYield = 0.0;

    public static PricingParametersAuthor MarketCalibration { get; } = PricingParametersAuthor.CalibrationFrom("market calibration");

    public async Task<IReadOnlyList<CalibrationOutcome>> ExecuteAsync(IReadOnlyCollection<string> underlyingSymbols, CancellationToken cancellationToken)
    {
        var riskFreeRate = await riskFreeRateSource.FindCurrentRiskFreeRateAsync(cancellationToken);
        var outcomes = new List<CalibrationOutcome>(underlyingSymbols.Count);
        foreach (var underlyingSymbol in underlyingSymbols)
        {
            outcomes.Add(await CalibrateUnderlyingAsync(underlyingSymbol, riskFreeRate, cancellationToken));
        }

        return outcomes;
    }

    private async Task<CalibrationOutcome> CalibrateUnderlyingAsync(string underlyingSymbol, double? riskFreeRate, CancellationToken cancellationToken)
    {
        if (riskFreeRate is not { } rate)
        {
            return new CalibrationOutcome(underlyingSymbol, null, "risk-free rate");
        }

        if (await volatilitySource.FindCurrentImpliedVolatilityAsync(underlyingSymbol, cancellationToken) is not { } volatility)
        {
            return new CalibrationOutcome(underlyingSymbol, null, "implied volatility index");
        }

        var current = await repository.FindAsync(underlyingSymbol, cancellationToken);
        var calibrated = current is null ? (volatility, rate, DefaultDividendYield) : current.CalibratedKeepingWhatIsForced(volatility, rate);
        if (calibrated is not var (calibratedVolatility, calibratedRate, dividendYield))
        {
            return new CalibrationOutcome(underlyingSymbol, null, null) { IsForcedByTheDesk = true };
        }

        var change = await setParameters.ExecuteAsync(
            new SetUnderlyingPricingParametersCommand(underlyingSymbol, calibratedVolatility, calibratedRate, dividendYield, current?.Version, current?.Hold ?? default, MarketCalibration),
            cancellationToken);
        return new CalibrationOutcome(underlyingSymbol, change, null);
    }
}
