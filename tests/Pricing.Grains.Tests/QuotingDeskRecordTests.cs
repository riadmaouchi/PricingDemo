using Quoting.Contracts;
using Quoting.Entities;
using Quoting.Grains;

namespace Pricing.Grains.Tests;

public sealed class QuotingDeskRecordTests
{
    private static readonly DateTimeOffset Morning = new(2026, 12, 28, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void A_desk_kept_before_halts_were_listed_comes_back_without_any()
    {
        var desk = new QuotingDeskRecord().ToDesk();

        desk.IsHalted.ShouldBeFalse();
        desk.LiftedHalts.ShouldBeEmpty();
    }

    [Fact]
    public void A_halt_kept_without_its_author_nor_its_reason_still_halts_the_desk()
    {
        new QuotingDeskRecord { HaltedAt = Morning }.ToDesk().Halt.ShouldBe(new DeskHalt(Morning, string.Empty, string.Empty));
        new QuotingDeskRecord { HaltedAt = Morning, HaltedBy = "alice", HaltReason = "venue outage" }.ToDesk().Halt.ShouldBe(new DeskHalt(Morning, "alice", "venue outage"));
    }

    [Fact]
    public void The_lifted_halts_come_back_as_they_were_kept()
    {
        var record = new QuotingDeskRecord { LiftedHalts = [new DeskLiftedHalt(Morning, "alice", "venue outage", Morning.AddMinutes(5), "bob")] };

        record.ToDesk().LiftedHalts.ShouldBe([new LiftedDeskHalt(new DeskHalt(Morning, "alice", "venue outage"), Morning.AddMinutes(5), "bob")]);
    }

    [Fact]
    public void A_desk_that_never_hedged_knows_every_hedge_and_one_that_did_only_those_from_now_on()
    {
        var hedge = new DeskHedgeLine(Guid.NewGuid(), "BTC", "Buy", 1m, 100m, "Kraken", Morning, "alice");
        var held = new DeskChainGreeks("BTC", DeskHedge.HeldWithoutExpiry, 100m, 0m);
        var option = held with { ExpiryDate = new DateOnly(2027, 1, 8) };

        new QuotingDeskRecord { HeldGreeks = [option], Hedges = [] }.ToHedgeLedger(Morning).CompleteSince.ShouldBe(DateTimeOffset.MinValue);
        new QuotingDeskRecord { Hedges = [hedge] }.ToHedgeLedger(Morning).CompleteSince.ShouldBe(Morning);
        new QuotingDeskRecord { HeldGreeks = [held] }.ToHedgeLedger(Morning).CompleteSince.ShouldBe(Morning);
        new QuotingDeskRecord { Hedges = [hedge], HedgeFlowsCompleteSince = Morning.AddDays(-1) }.ToHedgeLedger(Morning).CompleteSince.ShouldBe(Morning.AddDays(-1));
    }
}
