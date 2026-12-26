using TraderAgent.Entities;

namespace TraderAgent.UseCases;

public sealed record AssistantTurn(AssistedTrader Trader, TraderQuestion Question, string? Conversation, QuestionBudget Budget);

public interface IDeskAssistant
{
    IAsyncEnumerable<AnswerStep> AnswerAsync(AssistantTurn turn, CancellationToken cancellationToken);
}

public interface ITraderConversations
{
    Task<string?> ReadAsync(string trader, DateOnly day);

    Task KeepAsync(string trader, DateOnly day, string conversation);
}

public interface ITokenLedger
{
    Task<long> SpentAsync(string trader, DateOnly day);

    Task<long> SpendAsync(string trader, DateOnly day, long tokens);
}

public interface IAnswersInProgress
{
    Task<IAsyncDisposable?> TryStartAsync(string trader, TimeSpan longest);
}
