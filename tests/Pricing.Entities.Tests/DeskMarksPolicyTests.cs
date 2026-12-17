namespace Pricing.Entities.Tests;

public sealed class DeskMarksPolicyTests
{
    private static readonly DeskMarksPolicy Policy = DeskMarksPolicy.Default;
    private static readonly DateTimeOffset ChangedAt = new(2026, 12, 16, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_small_change_needs_no_reason()
    {
        Policy.RefusalOf(new DeskVolatilityMarks(1, 0), new DeskVolatilityMarks(3, -1), null).ShouldBeNull();
        Policy.IsLarge(new DeskVolatilityMarks(1, 0), new DeskVolatilityMarks(3, -1)).ShouldBeFalse();
        Policy.RefusalOf(new DeskVolatilityMarks(0.1, 0), new DeskVolatilityMarks(2.1, 0), null).ShouldBeNull();
    }

    [Fact]
    public void A_change_beyond_two_points_on_either_shift_needs_a_reason()
    {
        Policy.RefusalOf(DeskVolatilityMarks.Neutral, new DeskVolatilityMarks(2.5, 0), null).ShouldBe(DeskMarksRefusal.ReasonRequired);
        Policy.RefusalOf(DeskVolatilityMarks.Neutral, new DeskVolatilityMarks(0, -2.5), "   ").ShouldBe(DeskMarksRefusal.ReasonRequired);
        Policy.RefusalOf(DeskVolatilityMarks.Neutral, new DeskVolatilityMarks(0, -2.5), "earnings next week").ShouldBeNull();
        Policy.IsLarge(DeskVolatilityMarks.Neutral, new DeskVolatilityMarks(0, -2.5)).ShouldBeTrue();
    }

    [Fact]
    public void A_change_beyond_ten_points_is_refused_even_with_a_reason()
    {
        Policy.RefusalOf(new DeskVolatilityMarks(1, 0), new DeskVolatilityMarks(11.5, 0), "squeeze").ShouldBe(DeskMarksRefusal.ChangeTooLarge);
        Policy.RefusalOf(new DeskVolatilityMarks(1, 0), new DeskVolatilityMarks(11, 0), "squeeze").ShouldBeNull();
        Policy.RefusalOf(new DeskVolatilityMarks(0, 5), new DeskVolatilityMarks(0, -6), "skew flip").ShouldBe(DeskMarksRefusal.ChangeTooLarge);
    }

    [Fact]
    public void Going_back_to_the_market_is_always_allowed()
    {
        Policy.RefusalOf(new DeskVolatilityMarks(25, -15), DeskVolatilityMarks.Neutral, null).ShouldBeNull();
    }

    [Fact]
    public void A_reason_is_at_most_two_hundred_characters()
    {
        Policy.RefusalOf(DeskVolatilityMarks.Neutral, new DeskVolatilityMarks(3, 0), new string('x', 200)).ShouldBeNull();
        Policy.RefusalOf(DeskVolatilityMarks.Neutral, new DeskVolatilityMarks(3, 0), new string('x', 201)).ShouldBe(DeskMarksRefusal.ReasonTooLong);
        Policy.RefusalOf(new DeskVolatilityMarks(3, 0), DeskVolatilityMarks.Neutral, new string('x', 201)).ShouldBe(DeskMarksRefusal.ReasonTooLong);
    }

    [Fact]
    public void Marks_expire_a_day_after_they_were_set_and_neutral_marks_never()
    {
        Policy.HasExpired(new DeskVolatilityMarks(2, 0), ChangedAt, ChangedAt.AddHours(24).AddTicks(-1)).ShouldBeFalse();
        Policy.HasExpired(new DeskVolatilityMarks(2, 0), ChangedAt, ChangedAt.AddHours(24)).ShouldBeTrue();
        Policy.HasExpired(DeskVolatilityMarks.Neutral, ChangedAt, ChangedAt.AddDays(30)).ShouldBeFalse();
    }

    [Fact]
    public void The_change_is_the_larger_move_of_the_two_shifts()
    {
        DeskMarksPolicy.ChangeInPoints(new DeskVolatilityMarks(1, 2), new DeskVolatilityMarks(-1, 5)).ShouldBe(3);
        Policy.ShouldBe(new DeskMarksPolicy(2, 10, TimeSpan.FromHours(24)));
    }
}
