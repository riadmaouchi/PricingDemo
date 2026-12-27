namespace TraderAgent.Entities;

public sealed record DayOfTokens(DateOnly Day, long Tokens);

public sealed record ActionReview(DeskAction Action, int Proposed, int Accepted, int Rejected, int Unanswered, int OutOfDate, int RanAlone)
{
    public static ActionReview Of(DeskAction action, IReadOnlyCollection<ActionProposal> proposals) =>
        new(
            action,
            proposals.Count(proposal => !proposal.RanAlone),
            CountOf(proposals, ProposalStatus.Approved, ProposalStatus.Done, ProposalStatus.RefusedByTheDesk),
            CountOf(proposals, ProposalStatus.Rejected),
            CountOf(proposals, ProposalStatus.Expired),
            CountOf(proposals, ProposalStatus.OutOfDate),
            proposals.Count(proposal => proposal.RanAlone));

    private static int CountOf(IReadOnlyCollection<ActionProposal> proposals, params IReadOnlyList<ProposalStatus> endings) =>
        proposals.Count(proposal => !proposal.RanAlone && endings.Contains(proposal.Status));
}

public sealed record AssistantReview(IReadOnlyList<DayOfTokens> Tokens, IReadOnlyList<ActionReview> Actions);
