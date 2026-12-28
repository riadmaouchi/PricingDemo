namespace Quoting.Entities.Tests;

public sealed class DeskRiskLimitsTests
{
    private static readonly DateTimeOffset Now = new(2026, 11, 27, 22, 0, 0, TimeSpan.Zero);
    private static readonly DeskRiskLimits Limits = new(MaximumQuantity: 100m, MaximumPremiumPerTrade: 50_000m, MaximumOpenStreamsPerClient: 2);

    [Fact]
    public void A_request_is_admitted_within_the_quantity_and_open_stream_limits_of_a_running_desk() => Limits.RefusalOfRequest(100m, openStreamsOfTheClient: 1, isDeskHalted: false).ShouldBeNull();

    [Fact]
    public void A_request_is_refused_first_because_the_desk_is_halted_then_for_its_size_then_for_the_open_streams_of_the_client()
    {
        Limits.RefusalOfRequest(1_000m, openStreamsOfTheClient: 5, isDeskHalted: true).ShouldBe(RiskRefusal.DeskHalted);
        Limits.RefusalOfRequest(100.01m, openStreamsOfTheClient: 5, isDeskHalted: false).ShouldBe(RiskRefusal.QuantityTooLarge);
        Limits.RefusalOfRequest(10m, openStreamsOfTheClient: 2, isDeskHalted: false).ShouldBe(RiskRefusal.TooManyOpenStreams);
    }

    private static TradeExposure Exposure(decimal contracts = 10m, decimal net = 1_000m, decimal gross = 1_000m, decimal notional = 1_000_000m, decimal vega = 1_000m) =>
        new(contracts, net, gross, notional, vega);

    [Fact]
    public void A_trade_within_every_limit_is_accepted_and_the_defaults_are_known()
    {
        Limits.RefusalOfTrade(Exposure(contracts: 100m, net: 50_000m, gross: 50_000m, notional: 50_000_000m, vega: 100_000m)).ShouldBeNull();
        DeskRiskLimits.Default.ShouldBe(new DeskRiskLimits(1_000m, 5_000_000m, 10));
        (DeskRiskLimits.Default.MaximumNotionalPerTrade, DeskRiskLimits.Default.MaximumVegaPerVolatilityPointPerTrade).ShouldBe((50_000_000m, 100_000m));
    }

    [Fact]
    public void A_trade_is_refused_for_its_contracts_then_its_net_or_gross_premium_then_its_notional_then_its_vega()
    {
        Limits.RefusalOfTrade(Exposure(contracts: 100.01m, gross: 99_999_999m)).ShouldBe(RiskRefusal.QuantityTooLarge);
        Limits.RefusalOfTrade(Exposure(net: 50_000.01m)).ShouldBe(RiskRefusal.PremiumTooLarge);
        Limits.RefusalOfTrade(Exposure(net: 0m, gross: 50_000.01m, notional: 99_999_999m)).ShouldBe(RiskRefusal.PremiumTooLarge);
        Limits.RefusalOfTrade(Exposure(notional: 50_000_000.01m, vega: 99_999_999m)).ShouldBe(RiskRefusal.NotionalTooLarge);
        Limits.RefusalOfTrade(Exposure(vega: 100_000.01m)).ShouldBe(RiskRefusal.VegaTooLarge);
    }

    [Fact]
    public void A_halted_desk_records_who_halted_it_why_and_when_until_it_resumes()
    {
        var desk = new QuotingDesk();

        desk.HaltQuoting(Now, "trader", "  venue outage  ").ShouldBeTrue();
        desk.HaltQuoting(Now.AddSeconds(1), "other", "again").ShouldBeFalse();

        desk.Halt.ShouldBe(new DeskHalt(Now, "trader", "venue outage"));
        desk.ResumeQuoting(Now.AddMinutes(5), "other").ShouldBeTrue();
        desk.IsHalted.ShouldBeFalse();
        desk.ResumeQuoting(Now.AddMinutes(6), "other").ShouldBeFalse();
        desk.LiftedHalts.ShouldBe([new LiftedDeskHalt(new DeskHalt(Now, "trader", "venue outage"), Now.AddMinutes(5), "other")]);
    }

    private static LiftedDeskHalt LiftedAt(DateTimeOffset at) => new(new DeskHalt(at.AddMinutes(-1), "trader", "venue outage"), at, "trader");

    [Fact]
    public void Lifted_halts_are_kept_two_days_the_latest_first()
    {
        var kept = LiftedAt(Now - QuotingDesk.LiftedHaltRetention);
        var desk = new QuotingDesk(liftedHalts: [kept, LiftedAt(kept.LiftedAt.AddTicks(-1))]);

        desk.HaltQuoting(Now, "trader", "stale spot");
        desk.ResumeQuoting(Now, "other");

        desk.LiftedHalts.ShouldBe([new LiftedDeskHalt(new DeskHalt(Now, "trader", "stale spot"), Now, "other"), kept]);
    }

    [Fact]
    public void A_desk_halted_again_and_again_keeps_its_fifty_latest_halts()
    {
        var earlier = Enumerable.Range(1, QuotingDesk.KeptLiftedHalts).Select(minutes => LiftedAt(Now.AddMinutes(-minutes))).ToArray();
        var desk = new QuotingDesk(liftedHalts: earlier);

        desk.HaltQuoting(Now, "trader", "stale spot");
        desk.ResumeQuoting(Now, "trader");

        desk.LiftedHalts.Count.ShouldBe(50);
        desk.LiftedHalts.Skip(1).ShouldBe(earlier.Take(49));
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
