namespace PricingParameters.Entities;

public sealed record PricingParametersChangePolicy(
    double VolatilityReasonThresholdInPoints,
    double MaximumVolatilityChangeInPoints,
    double RateReasonThresholdInPoints,
    double MaximumRateChangeInPoints)
{
    public const int MaximumReasonLength = 200;

    public static readonly PricingParametersChangePolicy Default = new(5, 25, 1, 10);

    public PricingParametersRejection? RefusalOf(
        (double Volatility, double RiskFreeRate, double DividendYield) current,
        (double Volatility, double RiskFreeRate, double DividendYield) next,
        string? reason)
    {
        if (reason?.Trim().Length > MaximumReasonLength)
        {
            return PricingParametersRejection.ReasonTooLong;
        }

        var volatilityChange = PointsBetween(current.Volatility, next.Volatility);
        var rateChange = Math.Max(PointsBetween(current.RiskFreeRate, next.RiskFreeRate), PointsBetween(current.DividendYield, next.DividendYield));
        if (volatilityChange > MaximumVolatilityChangeInPoints || rateChange > MaximumRateChangeInPoints)
        {
            return PricingParametersRejection.ChangeTooLarge;
        }

        return IsLarge(current, next) && string.IsNullOrWhiteSpace(reason) ? PricingParametersRejection.ReasonRequired : null;
    }

    public bool IsLarge(
        (double Volatility, double RiskFreeRate, double DividendYield) current,
        (double Volatility, double RiskFreeRate, double DividendYield) next) =>
        PointsBetween(current.Volatility, next.Volatility) > VolatilityReasonThresholdInPoints
        || Math.Max(PointsBetween(current.RiskFreeRate, next.RiskFreeRate), PointsBetween(current.DividendYield, next.DividendYield)) > RateReasonThresholdInPoints;

    private static double PointsBetween(double current, double next) => Math.Round(Math.Abs(next - current) * 100, 9);
}
