namespace PricingParameters.Entities;

public enum PricingParametersRejection
{
    UnderlyingSymbolMissing,
    VolatilityOutOfRange,
    RiskFreeRateOutOfRange,
    DividendYieldOutOfRange,
    VersionConflict,
    ReasonRequired,
    ChangeTooLarge,
    ReasonTooLong,
    ExpiryHoldIncomplete,
}
