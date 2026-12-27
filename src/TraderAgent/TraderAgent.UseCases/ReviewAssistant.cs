using TraderAgent.Entities;

namespace TraderAgent.UseCases;

public interface IProposalHistory
{
    Task<IReadOnlyList<ActionProposal>> SinceAsync(string trader, DateTimeOffset since);
}

public interface ITokenHistory
{
    Task<IReadOnlyList<DayOfTokens>> SpentOnAsync(string trader, IReadOnlyList<DateOnly> days);
}

public sealed class ReviewAssistant(IProposalHistory proposals, ITokenHistory tokens, TimeProvider timeProvider)
{
    public const int MostDays = 30;

    public async Task<AssistantReview> OfAsync(string trader, int days)
    {
        var now = timeProvider.GetUtcNow();
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var firstDay = today.AddDays(1 - days);
        var proposed = await proposals.SinceAsync(trader, new DateTimeOffset(firstDay, TimeOnly.MinValue, TimeSpan.Zero));
        return new AssistantReview(
            await tokens.SpentOnAsync(trader, [.. Enumerable.Range(0, days).Select(firstDay.AddDays)]),
            [.. proposed.Select(proposal => proposal.At(now)).GroupBy(proposal => proposal.Proposed.Action).OrderBy(action => action.Key).Select(action => ActionReview.Of(action.Key, [.. action]))]);
    }
}
