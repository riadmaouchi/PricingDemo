namespace Quoting.Entities.Tests;

public sealed class DeskRiskLimitsTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 22, 0, 0, TimeSpan.Zero);
    private static readonly DeskRiskLimits Limits = new(MaximumQuantity: 100m, MaximumPremiumPerTrade: 50_000m, MaximumOpenStreamsPerClient: 2);

    [Fact]
    public void A_request_is_admitted_within_the_quantity_and_open_stream_limits_of_a_running_desk()
    {
        Limits.RefusalOfRequest(100m, openStreamsOfTheClient: 1, isDeskHalted: false).ShouldBeNull();
    }

    [Fact]
    public void A_request_is_refused_first_because_the_desk_is_halted_then_for_its_size_then_for_the_open_streams_of_the_client()
    {
        Limits.RefusalOfRequest(1_000m, openStreamsOfTheClient: 5, isDeskHalted: true).ShouldBe(RiskRefusal.DeskHalted);
        Limits.RefusalOfRequest(100.01m, openStreamsOfTheClient: 5, isDeskHalted: false).ShouldBe(RiskRefusal.QuantityTooLarge);
        Limits.RefusalOfRequest(10m, openStreamsOfTheClient: 2, isDeskHalted: false).ShouldBe(RiskRefusal.TooManyOpenStreams);
    }

    [Fact]
    public void A_trade_is_refused_when_its_premium_exceeds_the_limit_whichever_its_sign()
    {
        Limits.RefusalOfTrade(10m, 5_000m).ShouldBeNull();
        Limits.RefusalOfTrade(10m, 5_000.01m).ShouldBe(RiskRefusal.PremiumTooLarge);
        Limits.RefusalOfTrade(10m, -5_000.01m).ShouldBe(RiskRefusal.PremiumTooLarge);
        DeskRiskLimits.Default.ShouldBe(new DeskRiskLimits(1_000m, 5_000_000m, 10));
    }

    [Fact]
    public void A_halted_desk_records_who_halted_it_why_and_when_until_it_resumes()
    {
        var desk = new QuotingDesk();

        desk.HaltQuoting(Now, "trader", "  venue outage  ").ShouldBeTrue();
        desk.HaltQuoting(Now.AddSeconds(1), "other", "again").ShouldBeFalse();

        desk.Halt.ShouldBe(new DeskHalt(Now, "trader", "venue outage"));
        desk.ResumeQuoting().ShouldBeTrue();
        desk.IsHalted.ShouldBeFalse();
        desk.ResumeQuoting().ShouldBeFalse();
    }

    [Theory]
    [InlineData("   ")]
    [InlineData(null)]
    public void A_halt_without_a_reason_is_refused(string? reason)
    {
        var desk = new QuotingDesk();

        Should.Throw<ArgumentException>(() => desk.HaltQuoting(Now, "trader", reason ?? new string('x', QuoteStream.MaximumRejectionReasonLength + 1)));
        desk.IsHalted.ShouldBeFalse();
    }

    [Fact]
    public void A_halt_reason_of_exactly_the_maximum_length_is_kept_and_a_longer_one_is_refused_readably()
    {
        var desk = new QuotingDesk();

        Should.Throw<ArgumentException>(() => desk.HaltQuoting(Now, "trader", new string('x', QuoteStream.MaximumRejectionReasonLength + 1)))
            .Message.ShouldStartWith("A halt gives a reason of at most 200 characters.");
        desk.HaltQuoting(Now, "trader", new string('x', QuoteStream.MaximumRejectionReasonLength)).ShouldBeTrue();
    }

    [Fact]
    public void A_desk_restored_with_its_halt_is_still_halted()
    {
        var halt = new DeskHalt(Now, "alice", "venue outage");

        new QuotingDesk(halt).Halt.ShouldBe(halt);
        new QuotingDesk().IsHalted.ShouldBeFalse();
    }
}
