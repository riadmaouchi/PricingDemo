namespace Pricing.Entities;

public readonly record struct VenueForwardQuote(double Price, double IndexPrice, bool IsFuturesPrice, DateTimeOffset QuotedAt)
{
    public bool IsUsable => double.IsFinite(Price) && Price > 0 && double.IsFinite(IndexPrice) && IndexPrice > 0;

    public double CarryOver(double yearsToExpiry) => Math.Log(Price / IndexPrice) / yearsToExpiry;
}

public readonly record struct FuturesCarry(double Carry, int Venues, int FuturesPrices)
{
    public const double ShortestYearsToExpiry = 1.0 / 365;

    public static FuturesCarry? Of(IEnumerable<VenueForwardQuote> forwards, double yearsToExpiry)
    {
        if (!(yearsToExpiry >= ShortestYearsToExpiry))
        {
            return null;
        }

        var usable = forwards.Where(forward => forward.IsUsable).ToArray();
        if (usable.Length == 0)
        {
            return null;
        }

        var carries = usable.Select(forward => forward.CarryOver(yearsToExpiry)).Order().ToArray();
        var middle = carries.Length / 2;
        var median = carries.Length % 2 == 1 ? carries[middle] : (carries[middle - 1] + carries[middle]) / 2;
        return new FuturesCarry(median, usable.Length, usable.Count(forward => forward.IsFuturesPrice));
    }

    public UnderlyingMarket Apply(UnderlyingMarket market) => market with { DividendYield = market.RiskFreeRate - Carry };
}
