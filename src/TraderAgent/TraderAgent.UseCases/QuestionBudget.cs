namespace TraderAgent.UseCases;

public sealed class QuestionBudget(string trader, DateOnly day, TraderAgentLimits limits, ITokenLedger ledger)
{
    private int modelCalls;

    public async Task<AnswerEnding?> RefusalOfTheNextModelCallAsync()
    {
        if (modelCalls >= limits.MostModelCallsPerQuestion)
        {
            return AnswerEnding.TooManyReadings;
        }

        if (limits.DailyTokens.IsReachedBy(await SpentTodayAsync()))
        {
            return AnswerEnding.DailyTokensSpent;
        }

        modelCalls++;
        return null;
    }

    public Task<long> SpendAsync(long tokens) => ledger.SpendAsync(trader, day, tokens);

    public Task<long> SpentTodayAsync() => ledger.SpentAsync(trader, day);
}
