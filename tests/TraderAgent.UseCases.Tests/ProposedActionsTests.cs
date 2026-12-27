using Microsoft.Extensions.Time.Testing;
using TraderAgent.Entities;

namespace TraderAgent.UseCases.Tests;

public sealed class ProposedActionsTests
{
    private static readonly AssistedTrader Alice = new("sub-alice", "alice");

    private readonly DeskInMemory desk = new();
    private readonly FakeTimeProvider time = new(new DateTimeOffset(2026, 12, 28, 15, 0, 0, TimeSpan.Zero));

    private static Dictionary<DeskAction, ActionSetting> EveryActionAt(ActionAutonomy autonomy) => Enum.GetValues<DeskAction>().ToDictionary(action => action, _ => new ActionSetting(autonomy));

    private static AgentActionRules RulesOf(ActionAutonomy autonomy) =>
        new(EveryActionAt(autonomy), TimeSpan.FromSeconds(30), MostActionsPerMinute: 3, PauseBetweenActionsOnARequest: TimeSpan.FromSeconds(10));

    private TraderPolicies Policies(ActionAutonomy autonomy) => new(desk, RulesOf(autonomy), time);

    private ProposeAction Proposing(ActionAutonomy autonomy = ActionAutonomy.Propose) => new(desk, desk, desk, Policies(autonomy), RulesOf(autonomy), time);

    private DecideProposal Deciding(ActionAutonomy autonomy = ActionAutonomy.Propose) => new(desk, desk, desk, Policies(autonomy), time);

    private async Task<ActionProposal> ProposedPullAsync() => (await Proposing().PullAsync(Alice, DeskInMemory.Request, "venue down")).Proposal.ShouldNotBeNull();

    [Fact]
    public async Task A_proposal_is_kept_for_the_trader_and_runs_nothing()
    {
        var answer = await Proposing().PullAsync(Alice, DeskInMemory.Request, "venue down");

        answer.Kind.ShouldBe(ActionAnswerKind.WaitsForTheTrader);
        desk.Ran.ShouldBeEmpty();
        var kept = (await Deciding().LatestAsync("sub-alice")).ShouldHaveSingleItem();
        kept.ShouldBe(answer.Proposal);
        kept.Proposed.ShouldBe(new ProposedAction(DeskAction.PullPrice, DeskInMemory.Request, null, 0, 12, "venue down"));
        (await Deciding().LatestAsync("sub-bob")).ShouldBeEmpty();
        time.Advance(TimeSpan.FromSeconds(30));
        (await Deciding().LatestAsync("sub-alice")).ShouldHaveSingleItem().Status.ShouldBe(ProposalStatus.Expired);
    }

    [Theory]
    [InlineData(5, DeskAction.WidenSpread, 2)]
    [InlineData(1, DeskAction.NarrowSpread, 2)]
    public async Task The_desk_tells_a_wider_spread_from_a_tighter_one_not_the_model(int ticks, DeskAction action, int size) =>
        (await Proposing().SetHalfSpreadAsync(Alice, DeskInMemory.Request, ticks, "")).Proposal.ShouldNotBeNull().Proposed.ShouldBe(new ProposedAction(action, DeskInMemory.Request, ticks, size, 12, ""));

    [Fact]
    public async Task A_volatility_shift_is_measured_from_the_shift_in_force()
    {
        var shift = (await Proposing().ShiftVolatilityAsync(Alice, DeskInMemory.Request, -1.5m, "")).Proposal.ShouldNotBeNull().Proposed;

        shift.ShouldBe(new ProposedAction(DeskAction.ShiftVolatility, DeskInMemory.Request, -1.5m, 2, 12, ""));
    }

    private static ProposedMarks MarksOf(decimal atTheMoneyShift, decimal skewShift, string underlyingSymbol = "BTC", int day = 29) => new(underlyingSymbol, new DateOnly(2027, 1, day), atTheMoneyShift, skewShift);

    [Theory]
    [InlineData(2, -1, 1.5)]
    [InlineData(0.5, 2, 3)]
    [InlineData(-1, -2, 1.5)]
    public async Task A_change_of_marks_is_measured_by_its_largest_move_from_the_marks_in_force(double atTheMoneyShift, double skewShift, double size)
    {
        var marks = MarksOf((decimal)atTheMoneyShift, (decimal)skewShift);

        var answer = await Proposing(ActionAutonomy.Auto).ChangeMarksAsync(Alice, marks, "the smile lags");

        answer.Kind.ShouldBe(ActionAnswerKind.WaitsForTheTrader);
        answer.Proposal.ShouldNotBeNull().Proposed.ShouldBe(new ProposedAction(DeskAction.ChangeDeskMarks, null, null, (decimal)size, 4, "the smile lags", marks));
        desk.Ran.ShouldBeEmpty();
    }

    [Fact]
    public async Task Marks_already_in_force_or_of_a_chain_the_desk_does_not_value_are_never_proposed()
    {
        (await Proposing().ChangeMarksAsync(Alice, MarksOf(0.5m, -1), "")).ShouldBe(new ActionAnswer(ActionAnswerKind.ChangesNothing));
        (await Proposing().ChangeMarksAsync(Alice, MarksOf(1, 1, "DOGE"), "")).ShouldBe(new ActionAnswer(ActionAnswerKind.UnknownChain));
    }

    [Fact]
    public async Task The_marks_of_one_expiry_are_proposed_again_only_after_a_pause_another_expiry_at_once()
    {
        await Proposing().ChangeMarksAsync(Alice, MarksOf(1, 0), "");

        (await Proposing().ChangeMarksAsync(Alice, MarksOf(2, 0), "")).Kind.ShouldBe(ActionAnswerKind.TooManyActions);
        (await Proposing().ChangeMarksAsync(Alice, MarksOf(2, 0, day: 30), "")).Kind.ShouldBe(ActionAnswerKind.WaitsForTheTrader);
        time.Advance(TimeSpan.FromSeconds(10));
        (await Proposing().ChangeMarksAsync(Alice, MarksOf(2, 0), "")).Kind.ShouldBe(ActionAnswerKind.WaitsForTheTrader);
    }

    [Fact]
    public void Marks_are_of_the_same_chain_only_for_one_underlying_and_one_expiry()
    {
        MarksOf(1, 0).AreOfTheSameChainAs(MarksOf(2, 3)).ShouldBeTrue();
        MarksOf(1, 0).AreOfTheSameChainAs(MarksOf(1, 0, "ETH")).ShouldBeFalse();
        MarksOf(1, 0).AreOfTheSameChainAs(MarksOf(1, 0, day: 30)).ShouldBeFalse();
        MarksOf(1, 0).AreOfTheSameChainAs(null).ShouldBeFalse();
    }

    [Fact]
    public async Task Marks_are_approved_only_while_nobody_changed_them_since_the_proposal()
    {
        var first = (await Proposing().ChangeMarksAsync(Alice, MarksOf(1, 0), "")).Proposal.ShouldNotBeNull();
        var second = (await Proposing().ChangeMarksAsync(Alice, MarksOf(1, 0, day: 30), "")).Proposal.ShouldNotBeNull();

        (await Deciding().ApproveAsync(Alice, first.Id))!.Kind.ShouldBe(ActionAnswerKind.Done);
        desk.Ran.ShouldHaveSingleItem().ShouldBe((first.Proposed, "alice (assistant)"));
        desk.Marks = desk.Marks with { Version = 5 };
        (await Deciding().ApproveAsync(Alice, second.Id))!.Proposal!.Status.ShouldBe(ProposalStatus.OutOfDate);
        desk.Ran.Count.ShouldBe(1);
    }

    [Fact]
    public async Task What_the_request_does_not_allow_now_is_never_proposed()
    {
        var proposing = Proposing();
        (await proposing.PullAsync(Alice, Guid.NewGuid(), "")).ShouldBe(new ActionAnswer(ActionAnswerKind.UnknownRequest));
        (await proposing.ResumeAsync(Alice, DeskInMemory.Request, "")).ShouldBe(new ActionAnswer(ActionAnswerKind.NotPossibleNow));
        (await proposing.SetHalfSpreadAsync(Alice, DeskInMemory.Request, 0, "")).Kind.ShouldBe(ActionAnswerKind.NotPossibleNow);
        (await proposing.SetHalfSpreadAsync(Alice, DeskInMemory.Request, 3, "")).Kind.ShouldBe(ActionAnswerKind.ChangesNothing);
        (await proposing.ShiftVolatilityAsync(Alice, DeskInMemory.Request, 0.5m, "")).Kind.ShouldBe(ActionAnswerKind.ChangesNothing);

        desk.Situation = desk.Situation with { IsPricedAutomatically = false, CanBePulled = false, CanBeResumed = true };
        (await proposing.SetHalfSpreadAsync(Alice, DeskInMemory.Request, 5, "")).Kind.ShouldBe(ActionAnswerKind.NotPossibleNow);
        (await proposing.PullAsync(Alice, DeskInMemory.Request, "")).Kind.ShouldBe(ActionAnswerKind.NotPossibleNow);
        (await proposing.ResumeAsync(Alice, DeskInMemory.Request, "")).Kind.ShouldBe(ActionAnswerKind.WaitsForTheTrader);

        desk.Situation = desk.Situation with { IsPricedAutomatically = true, CanBePriced = false };
        (await proposing.SetHalfSpreadAsync(Alice, DeskInMemory.Request, 5, "")).Kind.ShouldBe(ActionAnswerKind.NotPossibleNow);
        (await proposing.ShiftVolatilityAsync(Alice, DeskInMemory.Request, 2, "")).Kind.ShouldBe(ActionAnswerKind.NotPossibleNow);
        desk.Ran.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_action_left_to_the_assistant_runs_at_once_signed_by_both_and_stays_in_the_history()
    {
        desk.Chosen["sub-alice"] = new AgentSettingsRevision(time.GetUtcNow(), "alice", EveryActionAt(ActionAutonomy.Auto));

        var answer = await Proposing(ActionAutonomy.Auto).HaltTheDeskAsync(Alice, new string('a', 600));

        answer.Kind.ShouldBe(ActionAnswerKind.Done);
        var (action, author) = desk.Ran.ShouldHaveSingleItem();
        (action.Action, action.Why.Length, author).ShouldBe((DeskAction.HaltDesk, 500, "alice (assistant)"));
        var kept = (await Deciding().LatestAsync("sub-alice")).ShouldHaveSingleItem();
        (kept.RanAlone, kept.Status, kept.SettledAt).ShouldBe((true, ProposalStatus.Done, time.GetUtcNow()));

        desk.Refuses = true;
        (await Proposing(ActionAutonomy.Auto).HaltTheDeskAsync(Alice, "")).Kind.ShouldBe(ActionAnswerKind.RefusedByTheDesk);
    }

    [Fact]
    public async Task The_assistant_never_acts_alone_for_a_trader_who_has_not_chosen_it()
    {
        desk.Chosen["sub-bob"] = new AgentSettingsRevision(time.GetUtcNow(), "bob", EveryActionAt(ActionAutonomy.Auto));

        (await Proposing(ActionAutonomy.Auto).HaltTheDeskAsync(Alice, "")).Kind.ShouldBe(ActionAnswerKind.WaitsForTheTrader);

        desk.Ran.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_action_the_trader_closes_stops_the_proposals_already_shown()
    {
        var proposal = await ProposedPullAsync();
        desk.Chosen["sub-alice"] = new AgentSettingsRevision(time.GetUtcNow(), "alice", EveryActionAt(ActionAutonomy.Off));

        (await Deciding().ApproveAsync(Alice, proposal.Id))!.Kind.ShouldBe(ActionAnswerKind.ActionTurnedOff);

        desk.Ran.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_closed_action_a_switched_off_assistant_or_a_halted_desk_keeps_no_proposal()
    {
        (await Proposing(ActionAutonomy.Off).PullAsync(Alice, DeskInMemory.Request, "")).ShouldBe(new ActionAnswer(ActionAnswerKind.ActionTurnedOff));
        desk.IsHalted = true;
        (await Proposing().PullAsync(Alice, DeskInMemory.Request, "")).ShouldBe(new ActionAnswer(ActionAnswerKind.DeskHalted));
        desk.SwitchedOff.Add("sub-alice");
        (await Proposing().PullAsync(Alice, DeskInMemory.Request, "")).ShouldBe(new ActionAnswer(ActionAnswerKind.AgentSwitchedOff));
        (await Deciding().LatestAsync("sub-alice")).ShouldBeEmpty();
    }

    [Fact]
    public async Task An_approved_proposal_runs_once_signed_by_the_trader_and_the_assistant()
    {
        var proposal = await ProposedPullAsync();

        var first = await Deciding().ApproveAsync(Alice, proposal.Id);
        var second = await Deciding().ApproveAsync(Alice, proposal.Id);

        first.ShouldNotBeNull().Kind.ShouldBe(ActionAnswerKind.Done);
        second.ShouldNotBeNull().Kind.ShouldBe(ActionAnswerKind.Done);
        desk.Ran.ShouldHaveSingleItem().ShouldBe((proposal.Proposed, "alice (assistant)"));
        (await desk.ReadAsync("sub-alice", proposal.Id)).ShouldNotBeNull().Status.ShouldBe(ProposalStatus.Done);
    }

    [Fact]
    public async Task An_approval_arriving_while_the_first_one_runs_does_not_run_the_action_again()
    {
        var proposal = await ProposedPullAsync();
        await desk.KeepAsync(proposal.ApprovedBy("sub-alice", 12, time.GetUtcNow()));

        (await Deciding().ApproveAsync(Alice, proposal.Id))!.Kind.ShouldBe(ActionAnswerKind.NotPossibleNow);

        desk.Ran.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_approval_another_replica_overtook_runs_nothing()
    {
        var proposal = await ProposedPullAsync();
        desk.AnotherReplicaDecidesFirst = true;

        var answer = (await Deciding().ApproveAsync(Alice, proposal.Id)).ShouldNotBeNull();

        (answer.Kind, answer.Proposal!.Status).ShouldBe((ActionAnswerKind.NotPossibleNow, ProposalStatus.Rejected));
        desk.Ran.ShouldBeEmpty();
    }

    [Fact]
    public async Task An_approval_after_the_request_changed_or_too_late_runs_nothing()
    {
        var changed = await ProposedPullAsync();
        desk.Situation = desk.Situation with { Version = 13 };
        (await Deciding().ApproveAsync(Alice, changed.Id))!.Proposal!.Status.ShouldBe(ProposalStatus.OutOfDate);
        (await desk.ReadAsync("sub-alice", changed.Id))!.Status.ShouldBe(ProposalStatus.OutOfDate);

        var late = await ProposedPullAsync();
        time.Advance(TimeSpan.FromSeconds(30));
        (await Deciding().ApproveAsync(Alice, late.Id))!.Proposal!.Status.ShouldBe(ProposalStatus.Expired);
        desk.Ran.ShouldBeEmpty();
    }

    [Fact]
    public async Task Switching_the_assistant_off_or_halting_the_desk_stops_the_proposals_already_shown()
    {
        var proposal = await ProposedPullAsync();
        desk.IsHalted = true;
        (await Deciding().ApproveAsync(Alice, proposal.Id))!.Kind.ShouldBe(ActionAnswerKind.DeskHalted);
        desk.SwitchedOff.Add("sub-alice");
        (await Deciding().ApproveAsync(Alice, proposal.Id))!.Kind.ShouldBe(ActionAnswerKind.AgentSwitchedOff);
        desk.Ran.ShouldBeEmpty();
    }

    [Fact]
    public async Task The_halt_of_the_desk_is_approved_without_a_request()
    {
        var proposal = (await Proposing().HaltTheDeskAsync(Alice, "venues disagree")).Proposal!;

        (await Deciding().ApproveAsync(Alice, proposal.Id))!.Kind.ShouldBe(ActionAnswerKind.Done);
    }

    [Fact]
    public async Task A_refusal_of_the_desk_is_told()
    {
        var proposal = await ProposedPullAsync();
        desk.Refuses = true;

        (await Deciding().ApproveAsync(Alice, proposal.Id))!.Kind.ShouldBe(ActionAnswerKind.RefusedByTheDesk);
    }

    [Fact]
    public async Task An_approval_of_a_request_the_desk_no_longer_holds_runs_nothing()
    {
        var gone = ActionProposal.Of(Guid.NewGuid(), "sub-alice", new ProposedAction(DeskAction.PullPrice, Guid.NewGuid(), null, 0, 1, "why"), time.GetUtcNow(), TimeSpan.FromSeconds(30));
        await desk.KeepAsync(gone);

        (await Deciding().ApproveAsync(Alice, gone.Id))!.Proposal!.Status.ShouldBe(ProposalStatus.OutOfDate);
        desk.Ran.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_rejected_proposal_never_runs_and_nobody_decides_for_another()
    {
        var proposal = await ProposedPullAsync();
        (await Deciding().ApproveAsync(new AssistedTrader("sub-bob", "bob"), proposal.Id)).ShouldBeNull();
        (await Deciding().RejectAsync("sub-bob", proposal.Id)).ShouldBeNull();

        (await Deciding().RejectAsync("sub-alice", proposal.Id))!.Status.ShouldBe(ProposalStatus.Rejected);
        (await Deciding().RejectAsync("sub-alice", proposal.Id))!.Status.ShouldBe(ProposalStatus.Rejected);
        (await Deciding().ApproveAsync(Alice, proposal.Id))!.Kind.ShouldBe(ActionAnswerKind.NotPossibleNow);
        desk.Ran.ShouldBeEmpty();
    }

    [Fact]
    public async Task A_request_is_left_alone_for_a_while_after_an_action_but_pulling_it_never_waits()
    {
        await Proposing().SetHalfSpreadAsync(Alice, DeskInMemory.Request, 5, "");

        time.Advance(TimeSpan.FromSeconds(9.9));
        (await Proposing().ShiftVolatilityAsync(Alice, DeskInMemory.Request, 2, "")).ShouldBe(new ActionAnswer(ActionAnswerKind.TooManyActions));
        (await Proposing().PullAsync(Alice, DeskInMemory.Request, "")).Kind.ShouldBe(ActionAnswerKind.WaitsForTheTrader);
        time.Advance(TimeSpan.FromSeconds(10));
        (await Proposing().ShiftVolatilityAsync(Alice, DeskInMemory.Request, 2, "")).Kind.ShouldBe(ActionAnswerKind.WaitsForTheTrader);
    }

    [Fact]
    public async Task A_trader_is_shown_so_many_actions_a_minute()
    {
        for (var halt = 0; halt < 3; halt++)
        {
            (await Proposing().HaltTheDeskAsync(Alice, "")).Kind.ShouldBe(ActionAnswerKind.WaitsForTheTrader);
        }

        (await Proposing().SetHalfSpreadAsync(Alice, DeskInMemory.Request, 5, "")).Kind.ShouldBe(ActionAnswerKind.TooManyActions);
        (await Proposing().SetHalfSpreadAsync(new AssistedTrader("sub-bob", "bob"), DeskInMemory.Request, 5, "")).Kind.ShouldBe(ActionAnswerKind.WaitsForTheTrader);
        time.Advance(TimeSpan.FromMinutes(1));
        (await Proposing().SetHalfSpreadAsync(Alice, DeskInMemory.Request, 5, "")).Kind.ShouldBe(ActionAnswerKind.WaitsForTheTrader);
    }
}
