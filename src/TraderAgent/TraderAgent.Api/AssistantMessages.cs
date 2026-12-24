namespace TraderAgent.Api;

public sealed record QuestionRequest(string? Text);

public sealed record AssistantStatusResponse(bool IsOn, long TokensSpentToday, long DailyTokens);

public sealed record AnswerEventResponse(string? Text = null, string? Reading = null, string? Ending = null, long? TokensSpentToday = null);
