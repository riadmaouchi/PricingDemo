using Microsoft.Extensions.Time.Testing;
using NSubstitute;
using TraderAgent.Adapters.Actions;
using TraderAgent.Adapters.Model;
using TraderAgent.Adapters.Readings;
using TraderAgent.Entities;
using TraderAgent.UseCases;

namespace TraderAgent.Adapters.Tests;

public sealed class AssistantActionsTests : IDisposable
{
    private static readonly Guid Request = Guid.Parse("0199a000-0000-7000-8000-000000000007");
    private static readonly AssistedTrader Ada = new("ada", "Ada");

    private readonly IDeskControls desk = Substitute.For<IDeskControls>();
    private readonly IActionProposals proposals = Substitute.For<IActionProposals>();
    private readonly IAgentSwitch agentSwitch = Substitute.For<IAgentSwitch>();
    private readonly CountedMeasurements measurements = new();
    private readonly FakeTimeProvider time = new(new DateTimeOffset(2026, 12, 28, 15, 0, 0, TimeSpan.Zero));

    public AssistantActionsTests()
    {
        proposals.LatestAsync("ada").Returns([]);
        desk.DescribeRequestAsync(Request).Returns(new ControlledRequest(12, true, 3, 0.5, CanBePulled: true, CanBeResumed: true, CanBePriced: true));
        desk.RunAsync(Arg.Any<ProposedAction>(), Arg.Any<string>()).Returns(true);
    }

    public void Dispose() => measurements.Dispose();

    private AssistantActions Actions(ActionAutonomy autonomy = ActionAutonomy.Propose)
    {
        var everyAction = Enum.GetValues<DeskAction>().ToDictionary(action => action, _ => new ActionSetting(autonomy));
        var rules = new AgentActionRules(everyAction, TimeSpan.FromSeconds(30), 10, TimeSpan.FromSeconds(10));
        var settings = Substitute.For<IAgentSettings>();
        settings.ReadAsync("ada").Returns(new AgentSettingsRevision(time.GetUtcNow(), "Ada", everyAction));
        return new AssistantActions(new ProposeAction(desk, proposals, agentSwitch, new TraderPolicies(settings, rules, time), rules, time), Ada, measurements.Metrics);
    }

    [Fact]
    public async Task Each_tool_proposes_its_own_action()
    {
        using var actions = Actions();

        await actions.PullAsync(Request.ToString(), "why");
        await actions.ResumeAsync(Request.ToString(), "why");
        await actions.SetHalfSpreadAsync(Request.ToString(), 5, "why");
        await actions.ShiftVolatilityAsync(Request.ToString(), -1, "why");
        await actions.HaltTheDeskAsync("why");

        proposals.ReceivedCalls().Where(call => call.GetMethodInfo().Name == nameof(IActionProposals.KeepAsync)).Select(call => ((ActionProposal)call.GetArguments()[0]!).Proposed)
            .Select(proposed => (proposed.Action, proposed.Value))
            .ShouldBe([(DeskAction.PullPrice, null), (DeskAction.ResumePrice, null), (DeskAction.WidenSpread, 5), (DeskAction.ShiftVolatility, -1), (DeskAction.HaltDesk, null)]);
    }

    [Fact]
    public async Task The_model_is_told_what_became_of_its_proposal()
    {
        using var proposing = Actions();
        using var closed = Actions(ActionAutonomy.Off);
        using var alone = Actions(ActionAutonomy.Auto);

        (await proposing.HaltTheDeskAsync("")).ShouldContain("Nothing has changed yet");
        (await alone.HaltTheDeskAsync("")).ShouldBe("Done.");
        (await closed.HaltTheDeskAsync("")).ShouldContain("does not let the assistant");
        (await proposing.PullAsync(Guid.NewGuid().ToString(), "")).ShouldContain("no such request");
        (await proposing.SetHalfSpreadAsync(Request.ToString(), 0, "")).ShouldContain("present state");
        (await proposing.SetHalfSpreadAsync(Request.ToString(), 3, "")).ShouldContain("already that way");
        desk.RunAsync(Arg.Any<ProposedAction>(), Arg.Any<string>()).Returns(false);
        (await alone.HaltTheDeskAsync("")).ShouldBe("Refused by the desk.");
        desk.IsDeskHaltedAsync().Returns(true);
        (await proposing.PullAsync(Request.ToString(), "")).ShouldContain("the desk is halted");
        agentSwitch.IsOffAsync("ada").Returns(true);
        (await proposing.PullAsync(Request.ToString(), "")).ShouldContain("switched the actions of the assistant off");
    }

    [Fact]
    public async Task The_model_is_told_to_stop_when_it_goes_too_fast()
    {
        proposals.LatestAsync("ada").Returns([ActionProposal.Of(Guid.NewGuid(), "ada", new ProposedAction(DeskAction.PullPrice, Request, null, 0, 12, ""), time.GetUtcNow(), TimeSpan.FromSeconds(30))]);
        using var actions = Actions();

        (await actions.SetHalfSpreadAsync(Request.ToString(), 5, "")).ShouldContain("Do not try again");
    }

    [Fact]
    public async Task A_refusal_counts_by_tool_and_reason_and_a_proposal_shown_is_no_refusal()
    {
        using var proposing = Actions();
        using var closed = Actions(ActionAutonomy.Off);

        await proposing.PullAsync(Request.ToString(), "");
        await proposing.PullAsync(Guid.NewGuid().ToString(), "");
        await proposing.ResumeAsync(Guid.NewGuid().ToString(), "");
        await proposing.SetHalfSpreadAsync(Request.ToString(), 3, "");
        await closed.ShiftVolatilityAsync(Request.ToString(), 1, "");
        await closed.HaltTheDeskAsync("");

        measurements.Counted.ShouldBe([
            "desk.agent.refusals 1 tool=propose_pull reason=UnknownRequest",
            "desk.agent.refusals 1 tool=propose_resume reason=UnknownRequest",
            "desk.agent.refusals 1 tool=propose_half_spread reason=ChangesNothing",
            "desk.agent.refusals 1 tool=propose_volatility_shift reason=ActionTurnedOff",
            "desk.agent.refusals 1 tool=propose_desk_halt reason=ActionTurnedOff",
        ]);
    }

    [Fact]
    public async Task Marks_are_proposed_for_the_chain_the_model_names()
    {
        desk.DescribeMarksAsync("BTC", new DateOnly(2027, 1, 29)).Returns(new HeldMarks(4, 0, 0));
        using var actions = Actions();

        (await actions.ChangeMarksAsync(" btc ", "2027-01-29", 1.5m, -0.5m, "why")).ShouldContain("Nothing has changed yet");
        (await actions.ChangeMarksAsync("DOGE", "2027-01-29", 1, 0, "why")).ShouldContain("values no such expiry");
        (await Should.ThrowAsync<ReadingUnavailableException>(() => actions.ChangeMarksAsync("BTC", "29 January", 1, 0, ""))).Message.ShouldContain("yyyy-MM-dd");

        await proposals.Received(1).KeepAsync(Arg.Is<ActionProposal>(proposal => proposal.Proposed.Marks == new ProposedMarks("BTC", new DateOnly(2027, 1, 29), 1.5m, -0.5m)));
        measurements.Counted.ShouldBe(["desk.agent.refusals 1 tool=propose_desk_marks reason=UnknownChain"]);
    }

    [Fact]
    public async Task An_identifier_that_is_not_one_is_explained_to_the_model()
    {
        using var actions = Actions();

        (await Should.ThrowAsync<ReadingUnavailableException>(() => actions.PullAsync("the first one", ""))).Message.ShouldContain("describe_requests");
    }

    [Theory]
    [InlineData(DeskAction.PullPrice, "propose_pull")]
    [InlineData(DeskAction.ResumePrice, "propose_resume")]
    [InlineData(DeskAction.WidenSpread, "propose_half_spread")]
    [InlineData(DeskAction.NarrowSpread, "propose_half_spread")]
    [InlineData(DeskAction.ShiftVolatility, "propose_volatility_shift")]
    [InlineData(DeskAction.ChangeDeskMarks, "propose_desk_marks")]
    [InlineData(DeskAction.HaltDesk, "propose_desk_halt")]
    public void Opening_one_action_offers_its_tool_only(DeskAction opened, string tool)
    {
        using var actions = Actions();
        var policy = new AgentPolicy(new Dictionary<DeskAction, ActionSetting> { [opened] = new(ActionAutonomy.Propose) }, new Dictionary<DeskAction, ActionSetting>());

        DeskReadingFunctions.Over(actions).Select(function => function.Name).Where(name => AssistantActions.IsOffered(name, policy)).ShouldBe([tool]);
        AssistantActions.IsOffered("describe_spot", policy).ShouldBeFalse();
    }

    [Fact]
    public void The_model_reads_only_the_instructions_that_fit_its_tools()
    {
        AssistantInstructions.For(proposesActions: false).ShouldContain("You can only read the desk.");
        AssistantInstructions.For(proposesActions: false).ShouldNotContain("you may propose");
        AssistantInstructions.For(proposesActions: true).ShouldContain("you may propose");
        AssistantInstructions.For(proposesActions: true).ShouldNotContain("You can only read the desk.");
    }
}
