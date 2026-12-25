using Instruments.Contracts.Products;
using QLNet;

namespace Instruments.Adapters.Tests;

public sealed class NewYorkStockExchangeCalendarTests
{
    private static readonly NewYorkStockExchangeCalendar Exchange = new();

    [Fact]
    public void Trading_days_are_those_of_quantlib_apart_from_juneteenth()
    {
        var oracle = new UnitedStates(UnitedStates.Market.NYSE);
        for (var date = new DateOnly(2022, 1, 1); date < new DateOnly(2060, 1, 1); date = date.AddDays(1))
        {
            if (date.Month != 6)
            {
                Exchange.IsTradingDay(date).ShouldBe(oracle.isBusinessDay(new Date(date.Day, date.Month, date.Year)), date.ToString("O"));
            }
        }
    }

    [Theory]
    [InlineData(2026, 6, 19)]
    [InlineData(2027, 6, 18)]
    [InlineData(2033, 6, 20)]
    public void Juneteenth_is_a_holiday_moved_to_the_nearest_weekday(int year, int month, int day)
    {
        var june = Enumerable.Range(1, 30).Select(date => new DateOnly(year, 6, date)).Where(date => date.DayOfWeek is not (DayOfWeek.Saturday or DayOfWeek.Sunday));

        june.Where(date => !Exchange.IsTradingDay(date)).ShouldBe([new DateOnly(year, month, day)]);
    }

    [Theory]
    [InlineData(2026, "2026-11-27", "2026-12-24")]
    [InlineData(2027, "2027-11-26")]
    [InlineData(2028, "2028-07-03", "2028-11-24")]
    public void The_exchange_closes_early_around_independence_day_thanksgiving_and_christmas(int year, params string[] shortDays)
    {
        Enumerable.Range(0, 365).Select(day => new DateOnly(year, 1, 1).AddDays(day)).Where(Exchange.IsShortDay)
            .ShouldBe(shortDays.Select(day => DateOnly.ParseExact(day, "yyyy-MM-dd")));
    }
}
