using Microsoft.Extensions.Time.Testing;
using TraderAgent.Entities;

namespace TraderAgent.UseCases.Tests;

public sealed class ReviewAssistantTests : IProposalHistory, ITokenHistory
{
    private static readonly DateTimeOffset Now = new(2026, 12, 28, 15, 0, 0, TimeSpan.Zero);

    private readonly List<ActionProposal> kept = [];
    private readonly List<DateTimeOffset> readSince = [];

    private ReviewAssistant Reviewing => new(this, this, new FakeTimeProvider(Now));

    public Task<IReadOnlyList<ActionProposal>> SinceAsync(string trader, DateTimeOffset since)
    {
        readSince.Add(since);
        return Task.FromResult<IReadOnlyList<ActionProposal>>([.. kept.Where(proposal => proposal.Trader == trader)]);
    }

    public Task<IReadOnlyList<DayOfTokens>> SpentOnAsync(string trader, IReadOnlyList<DateOnly> days) =>
        Task.FromResult<IReadOnlyList<DayOfTokens>>([.. days.Select(day => new DayOfTokens(day, day.Day * 10))]);

    private void Keep(DeskAction action, ProposalStatus status, bool ranAlone = false, string trader = "ada", int minutesAgo = 10) =>
        kept.Add(ActionProposal.Of(Guid.NewGuid(), trader, new ProposedAction(action, null, null, 0, 1, "why"), Now.AddMinutes(-minutesAgo), TimeSpan.FromMinutes(5)) with { Status = status, RanAlone = ranAlone });

    [Fact]
    public async Task Each_action_tells_what_the_trader_did_with_its_proposals()
    {
        Keep(DeskAction.WidenSpread, ProposalStatus.Done);
        Keep(DeskAction.WidenSpread, ProposalStatus.Approved);
        Keep(DeskAction.WidenSpread, ProposalStatus.RefusedByTheDesk);
        Keep(DeskAction.WidenSpread, ProposalStatus.Rejected);
        Keep(DeskAction.WidenSpread, ProposalStatus.Rejected);
        Keep(DeskAction.WidenSpread, ProposalStatus.OutOfDate);
        Keep(DeskAction.PullPrice, ProposalStatus.Done, ranAlone: true);
        Keep(DeskAction.PullPrice, ProposalStatus.Done);
        Keep(DeskAction.HaltDesk, ProposalStatus.Done, trader: "grace");

        var review = await Reviewing.OfAsync("ada", 7);

        review.Actions.ShouldBe(
        [
            new ActionReview(DeskAction.PullPrice, Proposed: 1, Accepted: 1, Rejected: 0, Unanswered: 0, OutOfDate: 0, RanAlone: 1),
            new ActionReview(DeskAction.WidenSpread, Proposed: 6, Accepted: 3, Rejected: 2, Unanswered: 0, OutOfDate: 1, RanAlone: 0),
        ]);
    }

    [Fact]
    public async Task A_proposal_left_without_an_answer_counts_as_unanswered_once_it_expired_only()
    {
        Keep(DeskAction.ShiftVolatility, ProposalStatus.Waiting, minutesAgo: 6);
        Keep(DeskAction.ShiftVolatility, ProposalStatus.Waiting, minutesAgo: 1);

        (await Reviewing.OfAsync("ada", 1)).Actions.ShouldBe([new ActionReview(DeskAction.ShiftVolatility, Proposed: 2, Accepted: 0, Rejected: 0, Unanswered: 1, OutOfDate: 0, RanAlone: 0)]);
    }

    [Theory]
    [InlineData(1, 28)]
    [InlineData(3, 26)]
    public async Task The_days_reviewed_end_today_and_start_at_midnight(int days, int firstDay)
    {
        var review = await Reviewing.OfAsync("ada", days);

        review.Tokens.Count.ShouldBe(days);
        review.Tokens[0].ShouldBe(new DayOfTokens(new DateOnly(2026, 12, firstDay), firstDay * 10));
        review.Tokens[^1].Day.ShouldBe(new DateOnly(2026, 12, 28));
        readSince.ShouldBe([new DateTimeOffset(2026, 12, firstDay, 0, 0, 0, TimeSpan.Zero)]);
        review.Actions.ShouldBeEmpty();
    }
}
