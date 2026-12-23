namespace Pricing.UseCases.Tests;

public sealed class RevaluationScheduleTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 25, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_chain_is_due_at_once_then_when_its_market_changes_or_time_decay_has_run()
    {
        var schedule = new RevaluationSchedule(TimeSpan.FromSeconds(1));

        schedule.IsDueAt(Now).ShouldBeTrue();
        schedule.RevaluedAt(Now);
        schedule.IsDueAt(Now.AddMilliseconds(999)).ShouldBeFalse();
        schedule.IsDueAt(Now.AddSeconds(1)).ShouldBeTrue();

        schedule.MarkChanged();
        (schedule.HasUnrevaluedChange, schedule.IsDueAt(Now.AddMilliseconds(1))).ShouldBe((true, true));
        schedule.RevaluedAt(Now.AddMilliseconds(1));
        (schedule.HasUnrevaluedChange, schedule.IsDueAt(Now.AddMilliseconds(2))).ShouldBe((false, false));
    }
}
