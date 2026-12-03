namespace Pricing.Entities;

public readonly struct ExpirySlice
{
    private ExpirySlice(UnderlyingMarket market, double yearsToExpiry)
    {
        Market = market;
        YearsToExpiry = yearsToExpiry;
        SquareRootOfYears = Math.Sqrt(yearsToExpiry);
        VolatilityTimesSquareRootOfYears = market.Volatility * SquareRootOfYears;
        RateDiscountFactor = Math.Exp(-market.RiskFreeRate * yearsToExpiry);
        DividendDiscountFactor = Math.Exp(-market.DividendYield * yearsToExpiry);
        DriftTimesYears = (market.RiskFreeRate - market.DividendYield + (0.5 * market.Volatility * market.Volatility)) * yearsToExpiry;
        DiscountedSpot = market.Spot * DividendDiscountFactor;
    }

    private ExpirySlice(in ExpirySlice source, double volatility)
    {
        Market = source.Market with { Volatility = volatility };
        YearsToExpiry = source.YearsToExpiry;
        SquareRootOfYears = source.SquareRootOfYears;
        VolatilityTimesSquareRootOfYears = volatility * source.SquareRootOfYears;
        RateDiscountFactor = source.RateDiscountFactor;
        DividendDiscountFactor = source.DividendDiscountFactor;
        DriftTimesYears = (source.Market.RiskFreeRate - source.Market.DividendYield + (0.5 * volatility * volatility)) * source.YearsToExpiry;
        DiscountedSpot = source.DiscountedSpot;
    }

    public UnderlyingMarket Market { get; }

    public double YearsToExpiry { get; }

    public double SquareRootOfYears { get; }

    public double VolatilityTimesSquareRootOfYears { get; }

    public double RateDiscountFactor { get; }

    public double DividendDiscountFactor { get; }

    public double DriftTimesYears { get; }

    public double DiscountedSpot { get; }

    public double Forward => RateDiscountFactor > 0 ? DiscountedSpot / RateDiscountFactor : double.NaN;

    public bool IsExpired => YearsToExpiry <= 0;

    public ExpirySlice WithVolatility(double volatility) => new(in this, volatility);

    public static ExpirySlice ForTimeToExpiry(UnderlyingMarket market, double yearsToExpiry) => new(market, Math.Max(yearsToExpiry, 0));
}
