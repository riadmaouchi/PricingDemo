using TraderAgent.Entities;

namespace TraderAgent.UseCases;

public sealed class DecideProposal(IDeskControls desk, IActionProposals proposals, IAgentSwitch agentSwitch, TraderPolicies policies, TimeProvider timeProvider)
{
    public async Task<IReadOnlyList<ActionProposal>> LatestAsync(string trader)
    {
        var now = timeProvider.GetUtcNow();
        return [.. (await proposals.LatestAsync(trader)).Select(proposal => proposal.At(now))];
    }

    public async Task<ActionAnswer?> ApproveAsync(AssistedTrader trader, Guid proposalId)
    {
        if (await proposals.ReadAsync(trader.Id, proposalId) is not { } held)
        {
            return null;
        }

        var condition = new DeskCondition(await agentSwitch.IsOffAsync(trader.Id), await desk.IsDeskHaltedAsync());
        if (ProposeAction.RefusalOf((await policies.OfAsync(trader.Id)).RulingOn(held.Proposed.Action, held.Proposed.Size, condition)) is { } refusal)
        {
            return new ActionAnswer(refusal, held.At(timeProvider.GetUtcNow()));
        }

        var decided = held.ApprovedBy(trader.Id, await CurrentVersionAsync(held.Proposed), timeProvider.GetUtcNow());
        return decided != held && decided.Status == ProposalStatus.Approved && await proposals.ReplaceAsync(held, decided)
            ? AnswerOf(await proposals.RunOnTheDeskAsync(desk, decided, trader.AsAuthor))
            : AnswerOf(await SettledAsync(held, decided));
    }

    public async Task<ActionProposal?> RejectAsync(string trader, Guid proposalId) =>
        await proposals.ReadAsync(trader, proposalId) is { } held
            ? await SettledAsync(held, held.RejectedBy(trader, timeProvider.GetUtcNow()))
            : null;

    private async Task<ActionProposal> SettledAsync(ActionProposal held, ActionProposal decided) =>
        decided == held || (decided.Status != ProposalStatus.Approved && await proposals.ReplaceAsync(held, decided))
            ? decided
            : await proposals.ReadAsync(held.Trader, held.Id) ?? held;

    private async Task<long> CurrentVersionAsync(ProposedAction action) =>
        action.Marks is { } marks ? (await desk.DescribeMarksAsync(marks.UnderlyingSymbol, marks.ExpiryDate))?.Version ?? -1
        : action.RequestId is { } requestId ? (await desk.DescribeRequestAsync(requestId))?.Version ?? -1
        : action.BasedOnVersion;

    private static ActionAnswer AnswerOf(ActionProposal proposal) =>
        new(proposal.Status == ProposalStatus.Done ? ActionAnswerKind.Done : proposal.Status == ProposalStatus.RefusedByTheDesk ? ActionAnswerKind.RefusedByTheDesk : ActionAnswerKind.NotPossibleNow, proposal);
}
