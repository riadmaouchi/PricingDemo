using Pricing.Entities;

namespace Pricing.UseCases;

public sealed record ChainPricingInputs(
    UnderlyingPricingParameters Parameters,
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
    public const string FromTheSmile = "Smile";
    public const string FromPutCallParity = "PutCallParity";
    public const string FromFutures = "Futures";
    public const string FromTheParameters = "Parameters";
    public const string ForcedByTheDesk = "ForcedByTheDesk";
}
