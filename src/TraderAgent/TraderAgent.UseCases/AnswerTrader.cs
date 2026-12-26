using System.Runtime.CompilerServices;
using TraderAgent.Entities;

namespace TraderAgent.UseCases;

public sealed class AnswerTrader(
    IDeskAssistant assistant,
    ITraderConversations conversations,
    ITokenLedger ledger,
    IAnswersInProgress answersInProgress,
    TraderAgentLimits limits,
    TimeProvider timeProvider)
{
    private static readonly TimeSpan GraceToKeepTheAnswer = TimeSpan.FromSeconds(30);

    public Task<long> TokensSpentTodayAsync(string trader) => ledger.SpentAsync(trader, Today());

    public async IAsyncEnumerable<AnswerStep> AskAsync(AssistedTrader trader, TraderQuestion question, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var day = Today();
        var budget = new QuestionBudget(trader.Id, day, limits, ledger);
        await using var answer = await answersInProgress.TryStartAsync(trader.Id, limits.LongestAnswer + GraceToKeepTheAnswer);
        if (answer is null)
        {
            yield return new AnswerEnded(AnswerEnding.AlreadyAnswering, await budget.SpentTodayAsync());
            yield break;
        }

        var turn = new AssistantTurn(trader, question, await conversations.ReadAsync(trader.Id, day), budget);
        var finished = new AssistantFinished(AnswerEnding.CutShort, null);
        await foreach (var step in WithinTheLongestAnswerAsync(turn, cancellationToken))
        {
            if (step is AssistantFinished last)
            {
                finished = last;
            }
            else
            {
                yield return step;
            }
        }

        if (finished is { Ending: AnswerEnding.Answered, Conversation: { } conversation })
        {
            await conversations.KeepAsync(trader.Id, day, conversation);
        }

        yield return new AnswerEnded(finished.Ending, await budget.SpentTodayAsync());
    }

    private DateOnly Today() => DateOnly.FromDateTime(timeProvider.GetUtcNow().UtcDateTime);

    private async IAsyncEnumerable<AnswerStep> WithinTheLongestAnswerAsync(AssistantTurn turn, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        using var tooSlow = new CancellationTokenSource(limits.LongestAnswer, timeProvider);
        using var stopped = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, tooSlow.Token);
        await using var steps = assistant.AnswerAsync(turn, stopped.Token).GetAsyncEnumerator(stopped.Token);
        while (true)
        {
            AnswerStep? step;
            try
            {
                step = await steps.MoveNextAsync() ? steps.Current : null;
            }
            catch (OperationCanceledException) when (tooSlow.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
            {
                step = new AssistantFinished(AnswerEnding.TooSlow, null);
            }

            if (step is null)
            {
                yield break;
            }

            yield return step;
            if (step is AssistantFinished)
            {
                yield break;
            }
        }
    }
}
