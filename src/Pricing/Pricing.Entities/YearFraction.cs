namespace Pricing.Entities;

public static class YearFraction
{
    private const double DaysPerYear = 365.0;

    public static double Actual365Fixed(DateTimeOffset from, DateTimeOffset to) => (to - from).TotalDays / DaysPerYear;
}
