using System.Globalization;

namespace TestCalendar;

internal sealed class TestClock(TimeSpan shift) : TimeProvider
{
    public const string DaysAheadVariable = "PRICING_TESTS_DAYS_AHEAD";

    public static TestClock Current { get; } = new(ShiftOf(Environment.GetEnvironmentVariable(DaysAheadVariable)));

    public TimeSpan Shift { get; } = shift;

    public override DateTimeOffset GetUtcNow() => base.GetUtcNow() + Shift;

    public static TimeSpan ShiftOf(string? daysAhead) =>
        int.TryParse(daysAhead, NumberStyles.Integer, CultureInfo.InvariantCulture, out var days) ? TimeSpan.FromDays(days) : TimeSpan.Zero;
}
