using TraderAgent.Entities;

namespace TraderAgent.UseCases.Tests;

public sealed class ActionProposalTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 15, 0, 0, TimeSpan.Zero);

    private static readonly ActionProposal Proposal = ActionProposal.Of(
        Guid.Parse("0199a000-0000-7000-8000-000000000001"),
        "alice",
        new ProposedAction(DeskAction.NarrowSpread, Guid.Parse("0199a000-0000-7000-8000-000000000007"), 1, 1, BasedOnVersion: 12, "the screen is tighter"),
        Now,
        TimeSpan.FromSeconds(30));

    [Fact]
    public void A_proposal_waits_for_its_trader_until_it_expires()
    {
        Proposal.Status.ShouldBe(ProposalStatus.Waiting);
        Proposal.SettledAt.ShouldBeNull();
        Proposal.ExpiresAt.ShouldBe(Now.AddSeconds(30));
        Proposal.At(Now.AddSeconds(29)).ShouldBe(Proposal);
        Proposal.At(Now.AddSeconds(30)).ShouldSatisfyAllConditions(
            expired => expired.Status.ShouldBe(ProposalStatus.Expired),
            expired => expired.SettledAt.ShouldBe(Now.AddSeconds(30)));
    }

    [Fact]
    public void Its_trader_approves_or_rejects_it()
    {
        var decidedAt = Now.AddSeconds(4);

        Proposal.ApprovedBy("alice", 12, decidedAt).ShouldSatisfyAllConditions(
            approved => approved.Status.ShouldBe(ProposalStatus.Approved),
            approved => approved.SettledAt.ShouldBe(decidedAt));
        Proposal.RejectedBy("alice", decidedAt).Status.ShouldBe(ProposalStatus.Rejected);
    }

    [Fact]
    public void Another_trader_decides_nothing()
    {
        Proposal.ApprovedBy("bob", 12, Now).ShouldBe(Proposal);
        Proposal.RejectedBy("bob", Now).ShouldBe(Proposal);
    }

    [Theory]
    [InlineData(11)]
    [InlineData(13)]
    public void An_approval_on_a_desk_that_moved_since_runs_nothing(long currentVersion) =>
        Proposal.ApprovedBy("alice", currentVersion, Now).Status.ShouldBe(ProposalStatus.OutOfDate);

    [Fact]
    public void A_proposal_is_settled_once()
    {
        var rejected = Proposal.RejectedBy("alice", Now.AddSeconds(1));

        rejected.ApprovedBy("alice", 12, Now.AddSeconds(2)).ShouldBe(rejected);
        rejected.At(Now.AddMinutes(1)).ShouldBe(rejected);
        Proposal.ApprovedBy("alice", 12, Now.AddSeconds(30)).Status.ShouldBe(ProposalStatus.Expired);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void A_proposal_nobody_has_time_to_read_is_refused(int seconds) =>
        Should.Throw<ArgumentOutOfRangeException>(() => ActionProposal.Of(Proposal.Id, "alice", Proposal.Proposed, Now, TimeSpan.FromSeconds(seconds)));
}
