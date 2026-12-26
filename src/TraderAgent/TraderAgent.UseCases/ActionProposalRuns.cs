using TraderAgent.Entities;

namespace TraderAgent.UseCases;

internal static class ActionProposalRuns
{
    public static async Task<ActionProposal> RunOnTheDeskAsync(this IActionProposals proposals, IDeskControls desk, ActionProposal approved, string author)
    {
        var ran = await desk.RunAsync(approved.Proposed, author) ? approved.Done() : approved.RefusedByTheDesk();
        await proposals.ReplaceAsync(approved, ran);
        return ran;
    }
}
