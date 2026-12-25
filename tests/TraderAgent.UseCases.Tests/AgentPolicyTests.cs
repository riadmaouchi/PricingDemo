using TraderAgent.Entities;

namespace TraderAgent.UseCases.Tests;

public sealed class AgentPolicyTests
{
    private static readonly DeskCondition OpenDesk = new(IsAgentSwitchedOff: false, IsDeskHalted: false);

    private static readonly Dictionary<DeskAction, ActionSetting> NothingChosen = [];

    private static Dictionary<DeskAction, ActionSetting> EveryActionAt(ActionAutonomy autonomy, decimal bound = 0) =>
        Enum.GetValues<DeskAction>().ToDictionary(action => action, _ => new ActionSetting(autonomy, bound));

    [Fact]
    public void An_action_the_desk_has_not_opened_is_neither_offered_nor_run()
    {
        var policy = new AgentPolicy(NothingChosen, EveryActionAt(ActionAutonomy.Auto, 10));

        policy.OfferedActions.ShouldBeEmpty();
        Enum.GetValues<DeskAction>().Select(action => policy.RulingOn(action, 1, OpenDesk)).ShouldAllBe(ruling => ruling == ActionRuling.ActionTurnedOff);
    }

    [Theory]
    [InlineData(DeskAction.PullPrice, ActionAutonomy.Auto)]
    [InlineData(DeskAction.HaltDesk, ActionAutonomy.Auto)]
    [InlineData(DeskAction.WidenSpread, ActionAutonomy.Bounded)]
    [InlineData(DeskAction.NarrowSpread, ActionAutonomy.Propose)]
    [InlineData(DeskAction.ResumePrice, ActionAutonomy.Propose)]
    [InlineData(DeskAction.ShiftVolatility, ActionAutonomy.Propose)]
    [InlineData(DeskAction.ChangeDeskMarks, ActionAutonomy.Propose)]
    public void Whatever_the_desk_opens_an_action_that_adds_risk_always_waits_for_the_trader(DeskAction action, ActionAutonomy most) =>
        new AgentPolicy(EveryActionAt(ActionAutonomy.Auto, 2), EveryActionAt(ActionAutonomy.Auto, 5)).SettingOf(action).ShouldBe(new ActionSetting(most, 2));

    [Fact]
    public void A_trader_tightens_the_ceiling_of_the_desk_and_never_loosens_it()
    {
        var policy = new AgentPolicy(
            new Dictionary<DeskAction, ActionSetting>
            {
                [DeskAction.PullPrice] = new(ActionAutonomy.Auto),
                [DeskAction.WidenSpread] = new(ActionAutonomy.Bounded, 2),
                [DeskAction.HaltDesk] = new(ActionAutonomy.Propose),
                [DeskAction.NarrowSpread] = new(ActionAutonomy.Propose),
            },
            new Dictionary<DeskAction, ActionSetting>
            {
                [DeskAction.PullPrice] = new(ActionAutonomy.Propose),
                [DeskAction.WidenSpread] = new(ActionAutonomy.Bounded, 1),
                [DeskAction.HaltDesk] = new(ActionAutonomy.Auto),
                [DeskAction.NarrowSpread] = new(ActionAutonomy.Off),
            });

        policy.SettingOf(DeskAction.PullPrice).ShouldBe(new ActionSetting(ActionAutonomy.Propose));
        policy.SettingOf(DeskAction.WidenSpread).ShouldBe(new ActionSetting(ActionAutonomy.Bounded, 1));
        policy.SettingOf(DeskAction.HaltDesk).ShouldBe(new ActionSetting(ActionAutonomy.Propose));
        policy.OfferedActions.ShouldBe([DeskAction.PullPrice, DeskAction.HaltDesk, DeskAction.WidenSpread]);
    }

    [Theory]
    [InlineData(-1, ActionRuling.WaitsForTheTrader)]
    [InlineData(0, ActionRuling.WaitsForTheTrader)]
    [InlineData(1, ActionRuling.RunsAtOnce)]
    [InlineData(2, ActionRuling.RunsAtOnce)]
    [InlineData(3, ActionRuling.WaitsForTheTrader)]
    public void A_bounded_action_runs_alone_up_to_its_bound(int ticks, ActionRuling ruling) =>
        new AgentPolicy(EveryActionAt(ActionAutonomy.Bounded, 2), NothingChosen).RulingOn(DeskAction.WidenSpread, ticks, OpenDesk).ShouldBe(ruling);

    [Fact]
    public void An_action_the_trader_must_approve_waits_and_one_left_to_the_agent_runs()
    {
        var policy = new AgentPolicy(EveryActionAt(ActionAutonomy.Auto), NothingChosen);

        policy.RulingOn(DeskAction.ShiftVolatility, 1, OpenDesk).ShouldBe(ActionRuling.WaitsForTheTrader);
        policy.RulingOn(DeskAction.PullPrice, 0, OpenDesk).ShouldBe(ActionRuling.RunsAtOnce);
    }

    [Fact]
    public void Switching_the_agent_off_stops_every_action_at_once()
    {
        var policy = new AgentPolicy(EveryActionAt(ActionAutonomy.Auto), NothingChosen);

        Enum.GetValues<DeskAction>().Select(action => policy.RulingOn(action, 1, OpenDesk with { IsAgentSwitchedOff = true })).ShouldAllBe(ruling => ruling == ActionRuling.AgentSwitchedOff);
    }

    [Fact]
    public void On_a_halted_desk_the_agent_may_only_halt_again()
    {
        var policy = new AgentPolicy(EveryActionAt(ActionAutonomy.Auto), NothingChosen);
        var halted = OpenDesk with { IsDeskHalted = true };

        policy.RulingOn(DeskAction.HaltDesk, 0, halted).ShouldBe(ActionRuling.RunsAtOnce);
        Enum.GetValues<DeskAction>().Except([DeskAction.HaltDesk]).Select(action => policy.RulingOn(action, 1, halted)).ShouldAllBe(ruling => ruling == ActionRuling.DeskHalted);
    }
}
