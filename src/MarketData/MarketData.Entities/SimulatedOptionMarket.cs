using System.Globalization;

namespace MarketData.Entities;

public static class SimulatedOptionMarket
{
    public const string Venue = "simulated";
    public const decimal TickSize = 0.5m;
    public const decimal QuotedAmount = 10m;

    private static readonly TimeSpan ExpiryTimeOfDay = TimeSpan.FromHours(8);
    private const double DaysPerYear = 365.0;
    private const decimal HalfSpreadShare = 0.02m;

    public static IReadOnlyList<DateOnly> ExpiriesAfter(DateOnly today, int weeklyExpiries, int monthlyExpiries)
    {
        var daysToFriday = ((int)DayOfWeek.Friday - (int)today.DayOfWeek + 7) % 7;
        var firstFriday = today.AddDays(daysToFriday == 0 ? 7 : daysToFriday);
        var weekly = Enumerable.Range(0, weeklyExpiries).Select(week => firstFriday.AddDays(7 * week));
        var monthly = Enumerable.Range(1, monthlyExpiries).Select(month => LastFridayOf(new DateOnly(today.Year, today.Month, 1).AddMonths(month)));
        return [.. weekly.Concat(monthly).Distinct().Order()];
    }

    public static IReadOnlyList<decimal> StrikesAround(decimal referencePrice, decimal strikeStep, decimal lowestShare, decimal highestShare)
    {
        var strikes = new List<decimal>();
        for (var strike = Math.Ceiling(referencePrice * lowestShare / strikeStep) * strikeStep; strike <= referencePrice * highestShare; strike += strikeStep)
        {
            strikes.Add(strike);
        }

        return strikes;
    }

    public static string VenueSymbolOf(string underlyingSymbol, DateOnly expiry, decimal strike, QuotedOptionRight right) =>
        string.Create(CultureInfo.InvariantCulture, $"SIM-{underlyingSymbol}-{expiry:ddMMMyy}-{strike:0.##}-{(right == QuotedOptionRight.Call ? "C" : "P")}").ToUpperInvariant();

    public static double YearsToExpiry(DateOnly expiry, DateTimeOffset now) =>
        (new DateTimeOffset(expiry.ToDateTime(TimeOnly.MinValue), TimeSpan.Zero) + ExpiryTimeOfDay - now).TotalDays / DaysPerYear;

    public static double BlackPrice(double spot, double strike, double years, double volatility, QuotedOptionRight right)
    {
        var intrinsic = right == QuotedOptionRight.Call ? Math.Max(spot - strike, 0) : Math.Max(strike - spot, 0);
        if (years <= 0 || volatility <= 0)
        {
            return intrinsic;
        }

        var deviation = volatility * Math.Sqrt(years);
        var above = (Math.Log(spot / strike) + (deviation * deviation / 2)) / deviation;
        var below = above - deviation;
        return right == QuotedOptionRight.Call
            ? (spot * NormalProbability(above)) - (strike * NormalProbability(below))
            : (strike * NormalProbability(-below)) - (spot * NormalProbability(-above));
    }

    public static ListedOptionQuote QuoteOf(string venueSymbol, decimal strike, QuotedOptionRight right, double spot, double years, double volatility, DateTimeOffset quotedAt)
    {
        var value = (decimal)BlackPrice(spot, (double)strike, years, volatility, right);
        var halfSpread = Math.Max(TickSize, value * HalfSpreadShare);
        var bid = Math.Floor((value - halfSpread) / TickSize) * TickSize;
        var ask = Math.Max(Math.Ceiling((value + halfSpread) / TickSize) * TickSize, TickSize);
        var mark = Math.Round(value / TickSize, MidpointRounding.AwayFromZero) * TickSize;
        return new ListedOptionQuote(venueSymbol, strike, right, bid > 0 ? bid : null, ask, mark, volatility, bid > 0 ? QuotedAmount : null, QuotedAmount, quotedAt);
    }

    private static DateOnly LastFridayOf(DateOnly firstOfMonth)
    {
        var last = firstOfMonth.AddMonths(1).AddDays(-1);
        return last.AddDays(-(((int)last.DayOfWeek - (int)DayOfWeek.Friday + 7) % 7));
    }

    private static double NormalProbability(double value) => 0.5 * Erfc(-value / Math.Sqrt(2));

    private static readonly double[] ErfcCoefficients = [-1.26551223, 1.00002368, 0.37409196, 0.09678418, -0.18628806, 0.27886807, -1.13520398, 1.48851587, -0.82215223, 0.17087277];

    private static double Erfc(double value)
    {
        var magnitude = Math.Abs(value);
        var t = 1 / (1 + (0.5 * magnitude));
        var polynomial = 0.0;
        for (var index = ErfcCoefficients.Length - 1; index >= 0; index--)
        {
            polynomial = ErfcCoefficients[index] + (t * polynomial);
        }

        var tail = t * Math.Exp((-magnitude * magnitude) + polynomial);
        return value >= 0 ? tail : 2 - tail;
    }
}
