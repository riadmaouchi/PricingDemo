using TraderAgent.Adapters.Model;
using TraderAgent.Entities;
using TraderAgent.UseCases;

namespace TraderAgent.Adapters.Actions;

public sealed class MeasuredActionProposals(IActionProposals proposals, TraderAgentMetrics metrics) : IActionProposals
{
    public async Task KeepAsync(ActionProposal proposal)
    {
        await proposals.KeepAsync(proposal);
        CountUnlessRunning(proposal);
    }

    public Task<ActionProposal?> ReadAsync(string trader, Guid id) => proposals.ReadAsync(trader, id);

    public Task<IReadOnlyList<ActionProposal>> LatestAsync(string trader) => proposals.LatestAsync(trader);

    public async Task<bool> ReplaceAsync(ActionProposal held, ActionProposal next)
    {
        var isReplaced = await proposals.ReplaceAsync(held, next);
        if (isReplaced)
        {
            CountUnlessRunning(next);
        }

        return isReplaced;
    }

    private void CountUnlessRunning(ActionProposal proposal)
    {
        if (proposal.Status != ProposalStatus.Approved)
        {
            metrics.Count(proposal);
        }
    }
}
