namespace Positions.Entities.Tests;

public sealed class TestClockTests
{
    [Fact]
    public void Reads_its_shift_in_days_and_moves_no_clock_without_one()
    {
        TestClock.ShiftOf("365").ShouldBe(TimeSpan.FromDays(365));
        TestClock.ShiftOf(null).ShouldBe(TimeSpan.Zero);
        TestClock.ShiftOf("next year").ShouldBe(TimeSpan.Zero);
        TestClock.Current.Shift.ShouldBe(TestClock.ShiftOf(Environment.GetEnvironmentVariable(TestClock.DaysAheadVariable)));
    }

    [Fact]
    public void Moves_the_real_time_by_its_shift()
    {
        var realTime = new TestClock(TimeSpan.Zero).GetUtcNow();

        var aYearAhead = new TestClock(TimeSpan.FromDays(365)).GetUtcNow();

        (aYearAhead - realTime).ShouldBeInRange(TimeSpan.FromDays(365), TimeSpan.FromDays(365) + TimeSpan.FromMinutes(1));
    }
}
