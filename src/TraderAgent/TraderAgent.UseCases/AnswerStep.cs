namespace TraderAgent.UseCases;

public enum AnswerEnding
{
    Answered,
    CutShort,
    DeclinedByTheModel,
    DailyTokensSpent,
    TooManyReadings,
    TooSlow,
    AlreadyAnswering,
    ModelUnavailable,
}

public abstract record AnswerStep;

public sealed record AnswerText(string Text) : AnswerStep;

public sealed record DeskRead(string Reading) : AnswerStep;

public sealed record AnswerEnded(AnswerEnding Ending, long TokensSpentToday) : AnswerStep;

public sealed record AssistantFinished(AnswerEnding Ending, string? Conversation) : AnswerStep;
