namespace Instruments.Contracts.Products;

public sealed class NewYorkStockExchangeCalendar : ITradingCalendar
{
    private const int FirstYearOfJuneteenth = 2022;

    public TimeOnly Opens { get; } = new(9, 30);

    public TimeOnly Closes { get; } = new(16, 0);

    public TimeOnly ClosesOnShortDays { get; } = new(13, 0);

    public bool IsTradingDay(DateOnly date) => !IsWeekend(date) && !HolidaysOf(date.Year).Contains(date);

    public bool IsShortDay(DateOnly date) =>
        IsTradingDay(date) && (date is { Month: 7, Day: 3 } or { Month: 12, Day: 24 } || date == ThanksgivingOf(date.Year).AddDays(1));

    private static IEnumerable<DateOnly> HolidaysOf(int year)
    {
        var newYear = new DateOnly(year, 1, 1);
        yield return newYear.DayOfWeek == DayOfWeek.Sunday ? newYear.AddDays(1) : newYear;
        yield return WeekdayOf(year, 1, DayOfWeek.Monday, 3);
        yield return WeekdayOf(year, 2, DayOfWeek.Monday, 3);
        yield return EasterOf(year).AddDays(-2);
        yield return WeekdayOf(year, 6, DayOfWeek.Monday, 1).AddDays(-7);
        if (year >= FirstYearOfJuneteenth)
        {
            yield return ObservedOn(new DateOnly(year, 6, 19));
        }

        yield return ObservedOn(new DateOnly(year, 7, 4));
        yield return WeekdayOf(year, 9, DayOfWeek.Monday, 1);
        yield return ThanksgivingOf(year);
        yield return ObservedOn(new DateOnly(year, 12, 25));
    }

    private static DateOnly ThanksgivingOf(int year) => WeekdayOf(year, 11, DayOfWeek.Thursday, 4);

    private static DateOnly ObservedOn(DateOnly holiday) => holiday.DayOfWeek switch
    {
        DayOfWeek.Saturday => holiday.AddDays(-1),
        DayOfWeek.Sunday => holiday.AddDays(1),
        _ => holiday,
    };

    private static DateOnly WeekdayOf(int year, int month, DayOfWeek weekday, int occurrence)
    {
        var first = new DateOnly(year, month, 1);
        return first.AddDays((((int)weekday - (int)first.DayOfWeek + 7) % 7) + (7 * (occurrence - 1)));
    }

    private static DateOnly EasterOf(int year)
    {
        var century = year / 100;
        var goldenNumber = year % 19;
        var moonCorrection = (century - (century / 4) - (((8 * century) + 13) / 25) + (19 * goldenNumber) + 15) % 30;
        var fullMoon = moonCorrection - (moonCorrection / 28 * (1 - (moonCorrection / 28 * (29 / (moonCorrection + 1)) * ((21 - goldenNumber) / 11))));
        var weekday = (year + (year / 4) + fullMoon + 2 - century + (century / 4)) % 7;
        var sundayOffset = fullMoon - weekday;
        var month = 3 + ((sundayOffset + 40) / 44);
        return new DateOnly(year, month, sundayOffset + 28 - (31 * (month / 4)));
    }

    private static bool IsWeekend(DateOnly date) => date.DayOfWeek is DayOfWeek.Saturday or DayOfWeek.Sunday;
}
