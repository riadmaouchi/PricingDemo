namespace Quoting.Entities.Tests;

public sealed class LimitRaisesTests
{
    private static readonly DateTimeOffset Afternoon = new(2026, 12, 28, 15, 30, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Midnight = new(2026, 12, 29, 0, 0, 0, TimeSpan.Zero);
    private static readonly DeskLimits Usual = new(new DeskGreekLimits(5_000_000m, 250_000m, 150_000m), new StressLossLimit(4_000_000m));
    private static readonly DeskTrader Alice = new("sub-alice", "alice");
    private static readonly DeskTrader Bob = new("sub-bob", "bob");

    private static LimitRaiseOutcome AskedBy(LimitRaises raises, DeskLimit limit = DeskLimit.NetVega, decimal raisedTo = 400_000m, string reason = " large client block ", DateTimeOffset? at = null) =>
        raises.Ask(limit, raisedTo, reason, Alice, Usual, at ?? Afternoon);

    [Fact]
    public void A_raise_changes_nothing_until_another_trader_approves_it()
    {
        var raises = new LimitRaises();
        var asked = AskedBy(raises).Raise.ShouldNotBeNull();

        asked.ShouldBe(new LimitRaise(asked.Id, DeskLimit.NetVega, 250_000m, 400_000m, "large client block", Alice, Afternoon, Midnight));
        raises.AppliedTo(Usual, Afternoon).ShouldBe(Usual);
        raises.Approve(asked.Id, Alice, Afternoon).ShouldBe(LimitRaiseRefusal.SameTrader);
        raises.AppliedTo(Usual, Afternoon).ShouldBe(Usual);

        raises.Approve(asked.Id, Bob, Afternoon.AddMinutes(2)).Raise.ShouldBe(asked with { ApprovedBy = Bob, ApprovedAt = Afternoon.AddMinutes(2) });
        raises.AppliedTo(Usual, Afternoon.AddMinutes(2)).ShouldBe(Usual with { Greeks = Usual.Greeks with { MaximumNetVegaPerVolatilityPoint = 400_000m } });
    }

    [Fact]
    public void A_trader_who_changed_name_is_still_the_same_trader()
    {
        var raises = new LimitRaises();
        var asked = AskedBy(raises).Raise.ShouldNotBeNull();

        raises.Approve(asked.Id, Alice with { Name = "bob" }, Afternoon).ShouldBe(LimitRaiseRefusal.SameTrader);
    }

    [Fact]
    public void A_raise_ends_by_itself_at_the_end_of_the_day()
    {
        var raises = new LimitRaises();
        var asked = AskedBy(raises).Raise.ShouldNotBeNull();
        raises.Approve(asked.Id, Bob, Afternoon);

        raises.AppliedTo(Usual, Midnight.AddTicks(-1)).Of(DeskLimit.NetVega).ShouldBe(400_000m);
        raises.AppliedTo(Usual, Midnight).ShouldBe(Usual);
        raises.OpenAt(Midnight).ShouldBeEmpty();
        raises.Approve(asked.Id, Bob, Midnight).ShouldBe(LimitRaiseRefusal.NoLongerAsked);
    }

    [Fact]
    public void A_raise_nobody_approved_before_the_end_of_the_day_can_no_longer_be()
    {
        var raises = new LimitRaises();
        var asked = AskedBy(raises).Raise.ShouldNotBeNull();

        raises.Approve(asked.Id, Bob, Midnight).ShouldBe(LimitRaiseRefusal.NoLongerAsked);
    }

    [Theory]
    [InlineData(250_000, LimitRaiseRefusal.NotAboveTheLimit)]
    [InlineData(250_001, null)]
    [InlineData(500_000, null)]
    [InlineData(500_001, LimitRaiseRefusal.TooHigh)]
    public void A_raise_goes_above_the_limit_and_at_most_to_twice_it(int raisedTo, LimitRaiseRefusal? refusal) =>
        AskedBy(new LimitRaises(), raisedTo: raisedTo).Refusal.ShouldBe(refusal);

    [Theory]
    [InlineData(0, LimitRaiseRefusal.ReasonMissing)]
    [InlineData(1, null)]
    [InlineData(200, null)]
    [InlineData(201, LimitRaiseRefusal.ReasonMissing)]
    public void A_raise_gives_a_reason(int length, LimitRaiseRefusal? refusal) =>
        AskedBy(new LimitRaises(), reason: $"  {new string('x', length)}  ").Refusal.ShouldBe(refusal);

    [Fact]
    public void A_limit_has_one_raise_at_a_time_and_another_limit_its_own()
    {
        var raises = new LimitRaises();
        var asked = AskedBy(raises).Raise.ShouldNotBeNull();

        AskedBy(raises, raisedTo: 300_000m).Refusal.ShouldBe(LimitRaiseRefusal.AlreadyAsked);
        AskedBy(raises, DeskLimit.StressLoss, 6_000_000m).Refusal.ShouldBeNull();
        raises.End(asked.Id, Afternoon).Raise.ShouldBe(asked);
        AskedBy(raises, raisedTo: 300_000m).Refusal.ShouldBeNull();
        raises.OpenAt(Afternoon).Select(raise => raise.Limit).ShouldBe([DeskLimit.StressLoss, DeskLimit.NetVega]);
    }

    [Fact]
    public void A_raise_ended_early_no_longer_applies_and_ends_once()
    {
        var raises = new LimitRaises();
        var asked = AskedBy(raises).Raise.ShouldNotBeNull();
        raises.Approve(asked.Id, Bob, Afternoon);
        raises.Approve(asked.Id, Bob, Afternoon).ShouldBe(LimitRaiseRefusal.NoLongerAsked);

        raises.End(asked.Id, Afternoon).Refusal.ShouldBeNull();

        raises.AppliedTo(Usual, Afternoon).ShouldBe(Usual);
        raises.End(asked.Id, Afternoon).ShouldBe(LimitRaiseRefusal.NoLongerAsked);
    }

    [Theory]
    [InlineData(DeskLimit.NetDollarDeltaPerUnderlying, 5_000_000)]
    [InlineData(DeskLimit.NetVega, 250_000)]
    [InlineData(DeskLimit.NetVegaPerExpiry, 150_000)]
    [InlineData(DeskLimit.StressLoss, 4_000_000)]
    public void Each_limit_is_raised_alone(DeskLimit limit, int usual)
    {
        Usual.Of(limit).ShouldBe(usual);
        var raised = Usual.With(limit, usual + 1m);

        foreach (var other in Enum.GetValues<DeskLimit>())
        {
            raised.Of(other).ShouldBe(other == limit ? usual + 1m : Usual.Of(other));
        }
    }

    [Fact]
    public void A_usual_limit_set_higher_than_the_raise_wins()
    {
        var approved = new LimitRaise(Guid.NewGuid(), DeskLimit.NetVega, 250_000m, 300_000m, "block", Alice, Afternoon, Midnight, Bob, Afternoon);

        new LimitRaises([approved]).AppliedTo(Usual.With(DeskLimit.NetVega, 350_000m), Afternoon).Of(DeskLimit.NetVega).ShouldBe(350_000m);
    }

    [Fact]
    public void An_unknown_limit_is_refused()
    {
        Should.Throw<ArgumentOutOfRangeException>(() => Usual.Of((DeskLimit)99));
        Should.Throw<ArgumentOutOfRangeException>(() => Usual.With((DeskLimit)99, 1m));
    }
}
