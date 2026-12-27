using NSubstitute;
using TraderAgent.Adapters.Actions;
using TraderAgent.Entities;
using TraderAgent.UseCases;

namespace TraderAgent.Adapters.Tests;

public sealed class MeasuredActionProposalsTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 15, 0, 0, TimeSpan.Zero);

    private static readonly ActionProposal Waiting = ActionProposal.Of(
        Guid.Parse("0199a000-0000-7000-8000-000000000001"),
        "ada",
        new ProposedAction(DeskAction.WidenSpread, Guid.Parse("0199a000-0000-7000-8000-000000000007"), 5, 2, 12, "thin market"),
        Now,
        TimeSpan.FromSeconds(30));

    private readonly IActionProposals kept = Substitute.For<IActionProposals>();
    private readonly CountedMeasurements measurements = new();
    private readonly MeasuredActionProposals proposals;

    public MeasuredActionProposalsTests()
    {
        kept.ReplaceAsync(Arg.Any<ActionProposal>(), Arg.Any<ActionProposal>()).Returns(true);
        proposals = new MeasuredActionProposals(kept, measurements.Metrics);
    }

    public void Dispose() => measurements.Dispose();

    [Fact]
    public async Task A_proposal_counts_when_it_is_shown_and_when_it_ends_never_while_it_runs()
    {
        var approved = Waiting.ApprovedBy("ada", 12, Now);

        await proposals.KeepAsync(Waiting);
        (await proposals.ReplaceAsync(Waiting, approved)).ShouldBeTrue();
        (await proposals.ReplaceAsync(approved, approved.Done())).ShouldBeTrue();

        await kept.Received(1).KeepAsync(Waiting);
        measurements.Counted.ShouldBe([
            "desk.agent.actions 1 action=WidenSpread outcome=Waiting alone=False",
            "desk.agent.actions 1 action=WidenSpread outcome=Done alone=False",
        ]);
    }

    [Fact]
    public async Task An_action_run_alone_counts_once_with_its_outcome()
    {
        var running = Waiting.RunningAlone();

        await proposals.KeepAsync(running);
        await proposals.ReplaceAsync(running, running.RefusedByTheDesk());

        measurements.Counted.ShouldBe(["desk.agent.actions 1 action=WidenSpread outcome=RefusedByTheDesk alone=True"]);
    }

    [Fact]
    public async Task A_decision_another_replica_made_first_is_not_counted_twice()
    {
        kept.ReplaceAsync(Arg.Any<ActionProposal>(), Arg.Any<ActionProposal>()).Returns(false);

        (await proposals.ReplaceAsync(Waiting, Waiting.RejectedBy("ada", Now))).ShouldBeFalse();

        measurements.Counted.ShouldBeEmpty();
    }

    [Fact]
    public async Task Proposals_are_read_as_they_are_kept()
    {
        kept.ReadAsync("ada", Waiting.Id).Returns(Waiting);
        kept.LatestAsync("ada").Returns([Waiting]);

        (await proposals.ReadAsync("ada", Waiting.Id)).ShouldBe(Waiting);
        (await proposals.LatestAsync("ada")).ShouldBe([Waiting]);
        measurements.Counted.ShouldBeEmpty();
    }
}
